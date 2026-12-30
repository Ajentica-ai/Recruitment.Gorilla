using System.Net;
using System.Net.Sockets;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Caching.Memory;

namespace Recruitment.Gorilla.API.Auth;

/// <summary>What a refused attempt is told (#267). The same for every refusal, so it says nothing about the account.</summary>
public record TooManyAttemptsDto(string Code, string Message, int RetryAfterSeconds)
{
    public static TooManyAttemptsDto For(TimeSpan wait)
    {
        var seconds = Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds));
        return new TooManyAttemptsDto("too_many_attempts", $"Too many attempts. Try again in {seconds} seconds.", seconds);
    }
}

/// <summary>
/// Slows down password guessing against one email, whichever addresses the guesses come from (#267): after
/// <see cref="MaxFailures"/> failures, nothing more is checked for <see cref="Wait"/>. A successful sign-in clears the
/// count. Emails without an account are counted the same way, so the limit does not reveal which ones exist.
///
/// In memory on purpose: it is a delay, not a lock on the account. It resets on a restart and is per API instance.
/// </summary>
public sealed class LoginThrottle(IMemoryCache cache, TimeProvider time)
{
    public const int MaxFailures = 5;
    public static readonly TimeSpan Wait = TimeSpan.FromMinutes(5);

    private readonly Lock _gate = new();

    private sealed class Attempts
    {
        public int Count;
        public DateTimeOffset WindowEnds;
    }

    /// <summary>
    /// Counts an attempt and returns null, or returns how long to wait. Counted before the password is checked, so a burst
    /// of parallel guesses gets no more tries than the same guesses one by one. <paramref name="justBlocked"/> is true
    /// for the first refusal only, to record it once.
    /// </summary>
    public TimeSpan? Begin(string email, out bool justBlocked)
    {
        justBlocked = false;
        var now = time.GetUtcNow();

        // One lock for all emails, because creating the entry has to be inside it: GetOrCreate can run twice at once, and
        // parallel first guesses would each get a counter of their own. Nothing slow happens in here.
        lock (_gate)
        {
            var attempts = cache.GetOrCreate(Key(email), entry =>
            {
                entry.SlidingExpiration = Wait * 2;
                return new Attempts();
            })!;

            if (now >= attempts.WindowEnds) attempts.Count = 0;
            if (attempts.Count > MaxFailures) return attempts.WindowEnds - now;

            attempts.Count++;
            if (attempts.Count <= MaxFailures)
            {
                // The wait runs from the last failure, and refused attempts do not extend it.
                attempts.WindowEnds = now + Wait;
                return null;
            }
            justBlocked = true;
            return attempts.WindowEnds - now;
        }
    }

    /// <summary>The right password was given.</summary>
    public void Clear(string email) => cache.Remove(Key(email));

    private static string Key(string email) => $"login-throttle:{email.Trim().ToUpperInvariant()}";
}

/// <summary>Per-address limits on the anonymous auth endpoints, and finding that address behind the proxies (#267).</summary>
public static class AuthRateLimits
{
    public const string Login = "auth-login";
    public const string Refresh = "auth-refresh";

    // Generous, because a whole office can share one address. The per-email limit is what stops guessing one password.
    public const int LoginsPerMinute = 30;
    public const int RefreshesPerMinute = 300;

    public static IServiceCollection AddAuthRateLimits(this IServiceCollection services)
    {
        services.AddSingleton<LoginThrottle>();
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, ct) =>
            {
                var wait = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var after) ? after : TimeSpan.FromMinutes(1);
                context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(AuthRateLimits))
                    .LogWarning("Too many requests to {Path} from {Address}.",
                        context.HttpContext.Request.Path, context.HttpContext.Connection.RemoteIpAddress);
                var body = TooManyAttemptsDto.For(wait);
                context.HttpContext.Response.Headers.RetryAfter = body.RetryAfterSeconds.ToString();
                await context.HttpContext.Response.WriteAsJsonAsync(body, ct);
            };
            options.AddPolicy(Login, http => PerAddress(http, LoginsPerMinute));
            options.AddPolicy(Refresh, http => PerAddress(http, RefreshesPerMinute));
        });
        return services;
    }

    private static RateLimitPartition<string> PerAddress(HttpContext http, int perMinute) =>
        // No address means no network connection: an in-process test server. In Development a developer's own machine is
        // skipped too, because the end-to-end suite signs in far more often than a person does.
        http.Connection.RemoteIpAddress is not { } address ||
        (IPAddress.IsLoopback(address) && http.RequestServices.GetRequiredService<IHostEnvironment>().IsDevelopment())
            ? RateLimitPartition.GetNoLimiter("not limited")
            : RateLimitPartition.GetFixedWindowLimiter(AddressKey(address), _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = perMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0,
            });

    /// <summary>The address, or for IPv6 its /64 network, since one connection gets that many addresses to choose from.</summary>
    public static string AddressKey(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (address.AddressFamily != AddressFamily.InterNetworkV6) return address.ToString();
        var bytes = address.GetAddressBytes();
        Array.Clear(bytes, 8, 8);
        return $"{new IPAddress(bytes)}/64";
    }

    /// <summary>
    /// The API sits behind one or two proxies (the web container's nginx, and the host's in front of it), so the connection
    /// itself only shows the last proxy, and everyone would share one limit. This walks X-Forwarded-For from the right past
    /// every private address, which are ours, and stops at the first public one. Anything further left was written by the
    /// client and is not believed. Only the address is taken: the forwarded host and scheme are unusable here, see
    /// <c>PublicLinks</c>.
    /// </summary>
    public static ForwardedHeadersOptions ForwardedAddress()
    {
        var options = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor, ForwardLimit = null };
        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();
        foreach (var network in new[] { "127.0.0.0/8", "10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "::1/128", "fc00::/7" })
            options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
        return options;
    }
}
