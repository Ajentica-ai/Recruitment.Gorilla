using System.Text.RegularExpressions;
using Microsoft.Extensions.Caching.Memory;
using Recruitment.Gorilla.API.DTOs;
using Recruitment.Gorilla.API.Models;

namespace Recruitment.Gorilla.API.Services;

/// <summary>
/// The employee lookup behind the referrer fields (#157). It keeps us within the directory's rate limit: searches are
/// cached for a minute, single employees for 15, and after a failure nothing is asked for 30 seconds. Nothing here
/// throws, and no answer from here may ever block saving a candidate. Search terms are not logged; they are people's names.
/// </summary>
public class EmployeeDirectoryService(
    IHrDirectorySettingsResolver settings, IHrDirectoryTransport transport, IMemoryCache cache, ILogger<EmployeeDirectoryService> logger)
{
    public const string NotConfigured = "not_configured";
    public const string Unavailable = "unavailable";
    public const string InvalidQuery = "invalid_query";

    private const int MinQuery = 2;
    private const int MaxQuery = 64;
    private const int MaxLimit = 25;
    private static readonly TimeSpan SearchTtl = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan EmployeeTtl = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan PauseAfterFailure = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Employees matching what was typed. A query under two characters answers <c>invalid_query</c> without a call, which
    /// also lets the client ask "is there a directory at all?" for free.
    /// </summary>
    public async Task<ReferrerOptionsDto> SearchAsync(string? query, int limit)
    {
        if (await settings.ResolveAsync() is not { } options) return ReferrerOptionsDto.Unavailable(NotConfigured);

        var q = Regex.Replace(query ?? "", @"\s+", " ").Trim().ToLowerInvariant();
        if (q.Length is < MinQuery or > MaxQuery) return ReferrerOptionsDto.Unavailable(InvalidQuery);
        limit = Math.Clamp(limit, 1, MaxLimit);

        var result = await AskAsync(options, $"search:{limit}:{q}", SearchTtl, () => transport.SearchAsync(q, limit, options));
        return ToDto(result);
    }

    /// <summary>One employee, leavers included. An id nobody has gives an empty list.</summary>
    public async Task<ReferrerOptionsDto> GetAsync(string employeeId)
    {
        if (await settings.ResolveAsync() is not { } options) return ReferrerOptionsDto.Unavailable(NotConfigured);
        if (!IsPossibleId(employeeId)) return ReferrerOptionsDto.Unavailable(InvalidQuery);
        return ToDto(await ResolveEmployeeAsync(options, employeeId.Trim()));
    }

    /// <summary>What to record as the source of a referral being saved. Never fails, whatever the directory does.</summary>
    public async Task<string> VerifyAsync(string? employeeId, string? email)
    {
        if (string.IsNullOrWhiteSpace(employeeId)) return ReferenceSources.Manual;
        try
        {
            if (await settings.ResolveAsync() is not { } options || !IsPossibleId(employeeId)) return ReferenceSources.DirectoryUnverified;

            var result = await ResolveEmployeeAsync(options, employeeId.Trim());
            return result.Outcome switch
            {
                DirectoryOutcome.Ok when string.Equals(result.Items[0].WorkEmail, email?.Trim(), StringComparison.OrdinalIgnoreCase) =>
                    ReferenceSources.Directory,
                DirectoryOutcome.NotFound or DirectoryOutcome.Purged => ReferenceSources.Manual,
                _ => ReferenceSources.DirectoryUnverified,
            };
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not verify a referrer against the employee directory.");
            return ReferenceSources.DirectoryUnverified;
        }
    }

    /// <summary>Tries the saved connection and says in plain words what is wrong. Works before the switch is on, and skips the cache.</summary>
    public async Task<TestHrDirectoryResultDto> TestAsync()
    {
        if (await settings.ResolveAsync(evenIfDisabled: true) is not { } options)
            return new TestHrDirectoryResultDto(false, "Save a directory address and API key first.");

        var error = (await transport.SearchAsync("te", 1, options)).Outcome switch
        {
            DirectoryOutcome.Ok => null,
            DirectoryOutcome.InvalidKey => "The directory did not accept the API key (401).",
            DirectoryOutcome.ForbiddenScope => "The API key is valid but has no directory:read scope (403).",
            DirectoryOutcome.RateLimited => "The directory is limiting requests (429). Try again in a minute.",
            DirectoryOutcome.NotFound => "The address answers, but has no employee search (404). Check the address.",
            DirectoryOutcome.InvalidRequest => "The directory rejected the request (400).",
            _ => "The directory could not be reached or gave an answer that could not be read.",
        };
        if (error is null) cache.Remove(DownKey(options));
        return new TestHrDirectoryResultDto(error is null, error);
    }

    // A letter or digit is required so that "." or ".." cannot change the address it becomes part of.
    private static bool IsPossibleId(string employeeId) =>
        employeeId.Trim().Length is > 0 and <= 64 && employeeId.Any(char.IsLetterOrDigit);

    private Task<DirectoryResult> ResolveEmployeeAsync(HrDirectoryOptions options, string employeeId) =>
        AskAsync(options, $"employee:{employeeId}", EmployeeTtl, () => transport.GetAsync(employeeId, options));

    private async Task<DirectoryResult> AskAsync(HrDirectoryOptions options, string key, TimeSpan ttl, Func<Task<DirectoryResult>> ask)
    {
        // Keyed by address too, so changing the settings never serves another directory's people.
        var cacheKey = $"hr-directory:{options.BaseUrl}:{key}";
        if (cache.TryGetValue(cacheKey, out DirectoryResult? cached)) return cached!;
        if (cache.TryGetValue(DownKey(options), out _)) return DirectoryResult.Failed(DirectoryOutcome.Unavailable);

        var result = await ask();
        switch (result.Outcome)
        {
            case DirectoryOutcome.Ok:
                cache.Set(cacheKey, result, ttl);
                break;
            case DirectoryOutcome.NotFound or DirectoryOutcome.Purged:
                // Briefly: someone who joined today may be added at any moment.
                cache.Set(cacheKey, result, SearchTtl);
                break;
            case DirectoryOutcome.InvalidRequest:
                break; // About this one question, not about the directory's health.
            default:
                var pause = result.RetryAfter > PauseAfterFailure ? result.RetryAfter.Value : PauseAfterFailure;
                cache.Set(DownKey(options), true, pause);
                logger.LogWarning("The employee directory answered {Outcome}; not asking again for {Seconds} s.", result.Outcome, pause.TotalSeconds);
                break;
        }
        return result;
    }

    private static string DownKey(HrDirectoryOptions options) => $"hr-directory:{options.BaseUrl}:down";

    private static ReferrerOptionsDto ToDto(DirectoryResult result) => result.Outcome switch
    {
        DirectoryOutcome.Ok => new ReferrerOptionsDto(true, null,
            result.Items.Select(e => new ReferrerOptionDto(
                e.EmployeeId!, e.FullName!, e.WorkEmail!, e.JobTitle, e.Department, e.Status != "inactive")).ToList(),
            result.Truncated),
        DirectoryOutcome.NotFound or DirectoryOutcome.Purged => new ReferrerOptionsDto(true, null, [], false),
        DirectoryOutcome.InvalidRequest => ReferrerOptionsDto.Unavailable(InvalidQuery),
        _ => ReferrerOptionsDto.Unavailable(Unavailable),
    };
}
