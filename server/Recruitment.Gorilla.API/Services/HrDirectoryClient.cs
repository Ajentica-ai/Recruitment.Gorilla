using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Recruitment.Gorilla.API.Services;

/// <summary>Connection to the GorillaHR employee directory. Also bound from the "HrDirectory" config section as a fallback.</summary>
public class HrDirectoryOptions
{
    public string BaseUrl { get; set; } = string.Empty;
    public string? ApiKey { get; set; }
    /// <summary>Config only. Short, because a recruiter may be waiting on a save.</summary>
    public int TimeoutSeconds { get; set; } = 5;
}

public enum DirectoryOutcome
{
    Ok,
    /// <summary>404: no such employee.</summary>
    NotFound,
    /// <summary>410: the record was erased on purpose.</summary>
    Purged,
    /// <summary>400: our request was not acceptable.</summary>
    InvalidRequest,
    /// <summary>401: missing or unknown key.</summary>
    InvalidKey,
    /// <summary>403: the key lacks the directory:read scope.</summary>
    ForbiddenScope,
    /// <summary>429.</summary>
    RateLimited,
    /// <summary>Anything else: 5xx, a redirect, a network error, a timeout or an unreadable answer.</summary>
    Unavailable,
}

/// <summary>One employee as the directory returns it. Unknown fields are ignored, as the contract asks.</summary>
public record DirectoryEmployee(
    [property: JsonPropertyName("employeeId")] string? EmployeeId,
    [property: JsonPropertyName("fullName")] string? FullName,
    [property: JsonPropertyName("workEmail")] string? WorkEmail,
    [property: JsonPropertyName("jobTitle")] string? JobTitle,
    [property: JsonPropertyName("department")] string? Department,
    [property: JsonPropertyName("status")] string? Status);

public record DirectoryResult(
    DirectoryOutcome Outcome, IReadOnlyList<DirectoryEmployee> Items, bool Truncated = false, TimeSpan? RetryAfter = null)
{
    public static DirectoryResult Failed(DirectoryOutcome outcome, TimeSpan? retryAfter = null) => new(outcome, [], false, retryAfter);
}

/// <summary>The network calls, behind an interface so tests can substitute a fake.</summary>
public interface IHrDirectoryTransport
{
    Task<DirectoryResult> SearchAsync(string query, int limit, HrDirectoryOptions options);
    Task<DirectoryResult> GetAsync(string employeeId, HrDirectoryOptions options);
}

/// <summary>
/// Talks to the GorillaHR directory (#157). Cloned from <see cref="HttpEmailApiTransport"/> with one deliberate
/// difference: this one NEVER THROWS. A failed email has to reach the outbox, but a directory outage must be invisible to
/// someone saving a candidate, so every failure comes back as an outcome.
/// </summary>
public class HttpHrDirectoryTransport(HttpClient http) : IHrDirectoryTransport
{
    private static readonly TimeSpan MaxRetryAfter = TimeSpan.FromMinutes(5);

    private sealed record SearchBody(
        [property: JsonPropertyName("items")] List<DirectoryEmployee?>? Items,
        [property: JsonPropertyName("truncated")] bool Truncated);

    public Task<DirectoryResult> SearchAsync(string query, int limit, HrDirectoryOptions options) =>
        SendAsync($"v1/employees/search?q={Uri.EscapeDataString(query)}&activeOnly=true&limit={limit}", options, json =>
        {
            var body = JsonSerializer.Deserialize<SearchBody>(json);
            return body?.Items is null
                ? DirectoryResult.Failed(DirectoryOutcome.Unavailable)
                : new DirectoryResult(DirectoryOutcome.Ok, body.Items.Where(IsUsable).Select(e => e!).Take(limit).ToList(), body.Truncated);
        });

    public Task<DirectoryResult> GetAsync(string employeeId, HrDirectoryOptions options) =>
        SendAsync($"v1/employees/{Uri.EscapeDataString(employeeId)}", options, json =>
        {
            var employee = JsonSerializer.Deserialize<DirectoryEmployee>(json);
            return IsUsable(employee)
                ? new DirectoryResult(DirectoryOutcome.Ok, [employee!])
                : DirectoryResult.Failed(DirectoryOutcome.Unavailable);
        });

    /// <summary>The three fields a referral stores, within the lengths the contract promises.</summary>
    private static bool IsUsable(DirectoryEmployee? e) =>
        !string.IsNullOrWhiteSpace(e?.EmployeeId) && e.EmployeeId.Length <= 64 &&
        !string.IsNullOrWhiteSpace(e.FullName) && e.FullName.Length <= 200 &&
        !string.IsNullOrWhiteSpace(e.WorkEmail) && e.WorkEmail.Length <= 200;

    private async Task<DirectoryResult> SendAsync(string path, HrDirectoryOptions options, Func<string, DirectoryResult> parse)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(options.BaseUrl.TrimEnd('/') + "/" + path));
            request.Headers.Add("X-API-Key", options.ApiKey ?? string.Empty);
            request.Headers.Accept.ParseAdd("application/json");

            using var response = await http.SendAsync(request);
            return response.StatusCode switch
            {
                HttpStatusCode.OK => parse(await response.Content.ReadAsStringAsync()),
                HttpStatusCode.NotFound => DirectoryResult.Failed(DirectoryOutcome.NotFound),
                HttpStatusCode.Gone => DirectoryResult.Failed(DirectoryOutcome.Purged),
                HttpStatusCode.BadRequest => DirectoryResult.Failed(DirectoryOutcome.InvalidRequest),
                HttpStatusCode.Unauthorized => DirectoryResult.Failed(DirectoryOutcome.InvalidKey),
                HttpStatusCode.Forbidden => DirectoryResult.Failed(DirectoryOutcome.ForbiddenScope),
                HttpStatusCode.TooManyRequests => DirectoryResult.Failed(DirectoryOutcome.RateLimited, RetryAfter(response)),
                _ => DirectoryResult.Failed(DirectoryOutcome.Unavailable),
            };
        }
        catch (Exception)
        {
            // Network error, timeout, malformed JSON, an unusable base URL or key: all the same to the caller.
            return DirectoryResult.Failed(DirectoryOutcome.Unavailable);
        }
    }

    /// <summary>Capped, so a wrong value cannot switch the lookup off for hours.</summary>
    private static TimeSpan? RetryAfter(HttpResponseMessage response) =>
        response.Headers.RetryAfter?.Delta is not { } delay ? null : delay < MaxRetryAfter ? delay : MaxRetryAfter;
}
