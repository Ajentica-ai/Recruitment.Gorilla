using System.Net;
using Microsoft.Extensions.Caching.Memory;
using Recruitment.Gorilla.API.Auth;

namespace Recruitment.Gorilla.Tests;

/// <summary>The per-email delay after failed sign-ins (#267). No database.</summary>
public class LoginThrottleTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly Clock _clock = new();
    private readonly LoginThrottle _throttle;
    public LoginThrottleTests() => _throttle = new LoginThrottle(new MemoryCache(new MemoryCacheOptions()), _clock);

    private TimeSpan? Try(string email = "ada@test.co") => _throttle.Begin(email, out _);
    private void Fail(int times) { for (var i = 0; i < times; i++) Assert.Null(Try()); }

    [Fact]
    public void The_sixth_attempt_waits_and_the_wait_is_not_extended_by_trying()
    {
        Fail(5);
        Assert.Equal(LoginThrottle.Wait, _throttle.Begin("ada@test.co", out var first));
        Assert.True(first);

        _clock.Now += TimeSpan.FromMinutes(4);
        Assert.Equal(TimeSpan.FromMinutes(1), _throttle.Begin("ada@test.co", out var second));
        Assert.False(second); // recorded once, not per refused attempt

        _clock.Now += TimeSpan.FromMinutes(1);
        Fail(5); // a full new set
        Assert.NotNull(Try());
    }

    [Fact]
    public void A_successful_sign_in_clears_the_count()
    {
        Fail(4);
        _throttle.Clear(" ADA@test.co ");
        Fail(5);
    }

    [Fact]
    public void Old_failures_are_forgotten()
    {
        Fail(4);
        _clock.Now += LoginThrottle.Wait;
        Fail(5);
    }

    [Fact]
    public void Case_and_spaces_do_not_give_more_tries_and_other_people_are_not_affected()
    {
        Fail(5);
        Assert.NotNull(Try("  Ada@TEST.co "));
        Assert.Null(Try("omar@test.co"));
    }

    [Fact]
    public async Task A_parallel_burst_gets_no_extra_tries()
    {
        var allowed = 0;
        var start = new ManualResetEventSlim();
        var tasks = Enumerable.Range(0, 64).Select(_ => Task.Factory.StartNew(() =>
        {
            start.Wait();
            if (Try() is null) Interlocked.Increment(ref allowed);
        }, TaskCreationOptions.LongRunning)).ToArray();
        start.Set();
        await Task.WhenAll(tasks);
        Assert.Equal(LoginThrottle.MaxFailures, allowed);
    }

    [Theory]
    [InlineData("203.0.113.7", "203.0.113.7")]
    [InlineData("::ffff:203.0.113.7", "203.0.113.7")]
    [InlineData("2001:db8:1:2:3:4:5:6", "2001:db8:1:2::/64")]
    [InlineData("2001:db8:1:2:ffff::1", "2001:db8:1:2::/64")]
    public void An_ipv6_network_counts_as_one_address(string address, string key) =>
        Assert.Equal(key, AuthRateLimits.AddressKey(IPAddress.Parse(address)));

    [Theory]
    [InlineData(0.2, 1)]
    [InlineData(59.1, 60)]
    public void The_wait_is_rounded_up_so_trying_then_always_works(double seconds, int told) =>
        Assert.Equal(told, TooManyAttemptsDto.For(TimeSpan.FromSeconds(seconds)).RetryAfterSeconds);
}
