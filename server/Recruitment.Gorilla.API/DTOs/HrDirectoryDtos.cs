namespace Recruitment.Gorilla.API.DTOs;

/// <summary>The employee directory settings (#157). Never carries the key.</summary>
public record HrDirectorySettingsDto(bool Enabled, string BaseUrl, bool ApiKeySet, bool ConfigFallback, DateTime? UpdatedAt);

/// <summary><c>ApiKey</c> is write-only: blank keeps the stored one.</summary>
public record UpsertHrDirectorySettingsDto(bool Enabled, string? BaseUrl, string? ApiKey);

public record TestHrDirectoryResultDto(bool Ok, string? Error);

/// <summary>An employee offered as a referrer.</summary>
public record ReferrerOptionDto(string EmployeeId, string FullName, string WorkEmail, string? JobTitle, string? Department, bool IsActive);

/// <summary>
/// The lookup's answer. Always a 200: a directory problem means "use the text fields", not an error to show or retry.
/// <c>Reason</c> is null, <c>not_configured</c>, <c>unavailable</c> or <c>invalid_query</c>, never the upstream's own text.
/// </summary>
public record ReferrerOptionsDto(bool Available, string? Reason, List<ReferrerOptionDto> Items, bool Truncated)
{
    public static ReferrerOptionsDto Unavailable(string reason) => new(false, reason, [], false);
}
