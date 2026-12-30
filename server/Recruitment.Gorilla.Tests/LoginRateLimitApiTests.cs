using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Recruitment.Gorilla.API.Auth;
using Recruitment.Gorilla.Tests.Infrastructure;

namespace Recruitment.Gorilla.Tests;

/// <summary>Sign-in limits through the real pipeline (#267), including which address counts behind the proxies.</summary>
[Collection(ApiCollection.Name)]
public class LoginRateLimitApiTests(ApiFixture fx)
{
    // The web container's nginx, as the API sees it.
    private const string WebContainer = "172.18.0.5";

    private static Task<HttpResponseMessage> LoginAsync(HttpClient client, string email, string password = "wrong", string? forwardedFor = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login") { Content = JsonContent.Create(new { email, password }) };
        if (forwardedFor is not null) request.Headers.TryAddWithoutValidation("X-Forwarded-For", forwardedFor);
        return client.SendAsync(request);
    }

    private static string Nobody() => $"{Guid.NewGuid():N}@test.local";

    private static async Task<HttpStatusCode> LastOf(int times, Func<Task<HttpResponseMessage>> send)
    {
        HttpStatusCode last = default;
        for (var i = 0; i < times; i++) last = (await send()).StatusCode;
        return last;
    }

    [Fact]
    public async Task Repeated_failures_for_one_email_are_refused_even_with_the_right_password_and_look_the_same_for_nobody()
    {
        var (known, _) = await fx.NewMustChangePasswordUserAsync(Roles.Recruiter);
        var answers = new List<string>();
        foreach (var email in new[] { known, Nobody() })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, await LastOf(LoginThrottle.MaxFailures, () => LoginAsync(fx.Client, email)));
            var refused = await LoginAsync(fx.Client, email, ApiFixture.Password);
            Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
            Assert.InRange(refused.Headers.RetryAfter!.Delta!.Value.TotalSeconds, 290, 300);

            var body = JsonDocument.Parse(await refused.Content.ReadAsStringAsync()).RootElement;
            Assert.Equal("too_many_attempts", body.GetProperty("code").GetString());
            answers.Add(string.Join(",", body.EnumerateObject().Select(p => p.Name)));
        }
        Assert.Equal(answers[0], answers[1]);
    }

    [Fact]
    public async Task A_few_mistakes_then_the_right_password_starts_over()
    {
        var (email, _) = await fx.NewMustChangePasswordUserAsync(Roles.Recruiter);
        for (var round = 0; round < 3; round++)
        {
            await LastOf(4, () => LoginAsync(fx.Client, email));
            Assert.Equal(HttpStatusCode.OK, (await LoginAsync(fx.Client, email, ApiFixture.Password)).StatusCode);
        }
    }

    [Fact]
    public async Task One_address_is_limited_across_emails_and_another_is_not()
    {
        var (client, host) = fx.ClientFrom(WebContainer);
        using var _ = host;
        const string attacker = "203.0.113.7, 172.18.0.1"; // the visitor, then the host's nginx

        Assert.Equal(HttpStatusCode.Unauthorized, await LastOf(AuthRateLimits.LoginsPerMinute, () => LoginAsync(client, Nobody(), forwardedFor: attacker)));
        var refused = await LoginAsync(client, Nobody(), forwardedFor: attacker);
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.NotNull(refused.Headers.RetryAfter);

        // Writing another address in front does not help: only the part the proxies added is believed.
        Assert.Equal(HttpStatusCode.TooManyRequests, (await LoginAsync(client, Nobody(), forwardedFor: $"198.51.100.1, {attacker}")).StatusCode);
        // Somebody else, through the same proxies, signs in as usual.
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, fx.AdminEmail, ApiFixture.Password, "203.0.113.8, 172.18.0.1")).StatusCode);
    }

    [Fact]
    public async Task A_client_that_reaches_the_api_directly_cannot_choose_its_address()
    {
        var (client, host) = fx.ClientFrom("203.0.113.50");
        using var _ = host;
        var n = 0;
        Assert.Equal(HttpStatusCode.TooManyRequests,
            await LastOf(AuthRateLimits.LoginsPerMinute + 1, () => LoginAsync(client, Nobody(), forwardedFor: $"198.51.100.{n++}")));
    }

    [Fact]
    public async Task Refresh_has_its_own_loose_limit()
    {
        var (client, host) = fx.ClientFrom("203.0.113.60");
        using var _ = host;
        await LastOf(AuthRateLimits.LoginsPerMinute + 1, () => LoginAsync(client, Nobody()));
        Assert.Equal(HttpStatusCode.Unauthorized, await LastOf(AuthRateLimits.RefreshesPerMinute, () => client.PostAsync("/api/auth/refresh", null)));
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.PostAsync("/api/auth/refresh", null)).StatusCode);
    }
}
