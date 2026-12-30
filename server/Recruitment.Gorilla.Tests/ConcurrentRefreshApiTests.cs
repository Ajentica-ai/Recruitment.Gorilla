using System.Net;
using Recruitment.Gorilla.Tests.Infrastructure;

namespace Recruitment.Gorilla.Tests;

/// <summary>Tabs share one refresh cookie, so two can renew the session at the same moment (#284). Neither may be signed out.</summary>
[Collection(ApiCollection.Name)]
public class ConcurrentRefreshApiTests(ApiFixture fx)
{
    private static string CookieOf(HttpResponseMessage resp) =>
        resp.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("rg_refresh=")).Split(';')[0];

    private static bool SetsCookie(HttpResponseMessage resp) => resp.Headers.Contains("Set-Cookie");

    private Task<HttpResponseMessage> PostAsync(HttpClient client, string action, string cookie)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, $"/api/auth/{action}");
        req.Headers.Add("Cookie", cookie);
        return client.SendAsync(req);
    }

    private async Task<string> SignInAsync(HttpClient client) =>
        CookieOf(await client.PostAsync("/api/auth/login", System.Net.Http.Json.JsonContent.Create(
            new { email = fx.RecruiterEmail, password = ApiFixture.Password })));

    [Fact]
    public async Task Refreshes_at_the_same_moment_all_succeed_and_leave_one_working_cookie()
    {
        using var client = fx.ClientWithoutCookies();
        for (var round = 0; round < 5; round++)
        {
            var cookie = await SignInAsync(client);

            var answers = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => PostAsync(client, "refresh", cookie)));

            Assert.All(answers, a => Assert.Equal(HttpStatusCode.OK, a.StatusCode));
            var winner = Assert.Single(answers, SetsCookie);
            Assert.Equal(HttpStatusCode.OK, (await PostAsync(client, "refresh", CookieOf(winner))).StatusCode);
        }
    }

    [Fact]
    public async Task Signing_out_while_another_tab_renews_ends_the_session()
    {
        using var client = fx.ClientWithoutCookies();
        for (var round = 0; round < 5; round++)
        {
            var cookie = await SignInAsync(client);

            var renewing = PostAsync(client, "refresh", cookie);
            var leaving = PostAsync(client, "logout", cookie);
            await Task.WhenAll(renewing, leaving);

            var renewed = await renewing;
            if (renewed.IsSuccessStatusCode && SetsCookie(renewed))
                Assert.Equal(HttpStatusCode.Unauthorized, (await PostAsync(client, "refresh", CookieOf(renewed))).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await PostAsync(client, "refresh", cookie)).StatusCode);
        }
    }
}
