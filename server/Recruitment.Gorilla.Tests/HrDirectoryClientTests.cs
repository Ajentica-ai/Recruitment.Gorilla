using System.Net;
using System.Net.Http.Headers;
using Recruitment.Gorilla.API.Services;

namespace Recruitment.Gorilla.Tests;

/// <summary>HttpHrDirectoryTransport (#157): the request it sends, every status it maps, and that it never throws.</summary>
public class HrDirectoryClientTests
{
    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public HttpRequestMessage? Last;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Last = request;
            return Task.FromResult(respond(request));
        }
    }

    private static readonly HrDirectoryOptions Options = new() { BaseUrl = "https://hr.example.com/api/", ApiKey = "k-1" };
    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body) };
    private static HttpHrDirectoryTransport Transport(Func<HttpRequestMessage, HttpResponseMessage> respond) =>
        new(new HttpClient(new StubHandler(respond)));

    private const string Employee =
        """{"employeeId":"AJ-1","fullName":"Nusrat Jahan","workEmail":"n@ajentica.ai","jobTitle":null,"department":"Eng","status":"active","exitDate":null,"updatedAt":"2026-10-01T09:12:44Z","new":{"x":1}}""";

    [Fact]
    public async Task Search_sends_the_key_and_an_escaped_query_and_reads_the_items()
    {
        var handler = new StubHandler(_ => Json($$"""{"items":[{{Employee}}],"total":34,"truncated":true}"""));
        var result = await new HttpHrDirectoryTransport(new HttpClient(handler)).SearchAsync("a&b c", 10, Options);

        Assert.Equal("https://hr.example.com/api/v1/employees/search?q=a%26b%20c&activeOnly=true&limit=10", handler.Last!.RequestUri!.AbsoluteUri);
        Assert.Equal("k-1", handler.Last.Headers.GetValues("X-API-Key").Single());
        Assert.Equal(DirectoryOutcome.Ok, result.Outcome);
        Assert.True(result.Truncated);
        Assert.Equal("Nusrat Jahan", Assert.Single(result.Items).FullName);
    }

    [Fact]
    public async Task An_id_cannot_leave_its_path_segment()
    {
        var handler = new StubHandler(_ => Json(Employee));
        await new HttpHrDirectoryTransport(new HttpClient(handler)).GetAsync("a/../../x?y", Options);
        Assert.Equal("https://hr.example.com/api/v1/employees/a%2F..%2F..%2Fx%3Fy", handler.Last!.RequestUri!.AbsoluteUri);
    }

    [Theory]
    [InlineData(400, DirectoryOutcome.InvalidRequest)]
    [InlineData(401, DirectoryOutcome.InvalidKey)]
    [InlineData(403, DirectoryOutcome.ForbiddenScope)]
    [InlineData(404, DirectoryOutcome.NotFound)]
    [InlineData(410, DirectoryOutcome.Purged)]
    [InlineData(429, DirectoryOutcome.RateLimited)]
    [InlineData(500, DirectoryOutcome.Unavailable)]
    [InlineData(503, DirectoryOutcome.Unavailable)]
    [InlineData(302, DirectoryOutcome.Unavailable)]
    [InlineData(204, DirectoryOutcome.Unavailable)]
    public async Task Each_status_has_its_outcome(int status, DirectoryOutcome expected)
    {
        var transport = Transport(_ => new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent("""{"error":"x"}""") });
        Assert.Equal(expected, (await transport.SearchAsync("nus", 10, Options)).Outcome);
        Assert.Equal(expected, (await transport.GetAsync("AJ-1", Options)).Outcome);
    }

    [Fact]
    public async Task Retry_after_is_read_and_capped()
    {
        async Task<TimeSpan?> After(int seconds) => (await Transport(_ => new HttpResponseMessage(HttpStatusCode.TooManyRequests)
        {
            Headers = { RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(seconds)) },
        }).SearchAsync("nus", 10, Options)).RetryAfter;

        Assert.Equal(TimeSpan.FromSeconds(60), await After(60));
        Assert.Equal(TimeSpan.FromMinutes(5), await After(1_000_000));
    }

    [Fact]
    public async Task A_network_failure_a_timeout_and_an_unusable_address_are_unavailable_not_exceptions()
    {
        foreach (var ex in new Exception[] { new HttpRequestException("dns"), new TaskCanceledException("timeout"), new IOException("reset") })
            Assert.Equal(DirectoryOutcome.Unavailable, (await Transport(_ => throw ex).SearchAsync("nus", 10, Options)).Outcome);

        foreach (var bad in new[] { new HrDirectoryOptions { BaseUrl = "nonsense" }, new HrDirectoryOptions { BaseUrl = "https://x.test", ApiKey = "a\r\nb" } })
            Assert.Equal(DirectoryOutcome.Unavailable, (await Transport(_ => Json("{}")).GetAsync("AJ-1", bad)).Outcome);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html>")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"items":"no"}""")]
    [InlineData("""{"employeeId":5}""")]
    public async Task Unreadable_answers_are_unavailable(string body)
    {
        var transport = Transport(_ => Json(body));
        Assert.Equal(DirectoryOutcome.Unavailable, (await transport.SearchAsync("nus", 10, Options)).Outcome);
        Assert.Equal(DirectoryOutcome.Unavailable, (await transport.GetAsync("AJ-1", Options)).Outcome);
    }

    [Fact]
    public async Task Entries_without_the_fields_a_referral_needs_are_dropped()
    {
        var result = await Transport(_ => Json($$"""{"items":[null,{"employeeId":"AJ-2","fullName":"","workEmail":"x@y.z"},{{Employee}}]}""")).SearchAsync("nus", 10, Options);
        Assert.Equal("AJ-1", Assert.Single(result.Items).EmployeeId);
    }
}
