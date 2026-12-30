using Recruitment.Gorilla.API.DTOs;

namespace Recruitment.Gorilla.API.Services;

/// <summary>
/// The longest value each candidate field can hold, mirroring <c>AppDbContext</c>. Without this an over-long value was a
/// database error and a 500 (#269). Draft approval and draft save use it; the other candidate endpoints follow with #270.
/// The client has the same numbers in <c>utils/candidateFieldLimits.ts</c>.
/// </summary>
public static class CandidateFieldLimits
{
    public const int Email = 200;
    public const int Phone = 50;
    public const int CurrentTitle = 200;
    public const int RelevantExperience = 100;
    public const int Location = 200;
    public const int SourceDetail = 300;
    public const int Url = 500;
    public const int ReferenceEmployeeId = 100;

    private const int RowText = 200;
    private const int ShortText = 50;
    private const int Duration = 100;
    // A MySQL text column holds 65,535 bytes, and a character takes up to four.
    private const int Description = 16_000;

    /// <summary>The first value that is too long, as a message naming its field, or null when all fit.</summary>
    public static string? FirstTooLong(params (string Label, string? Value, int Max)[] fields)
    {
        foreach (var (label, value, max) in fields)
            if (value?.Trim().Length > max)
                return $"{label} cannot be longer than {max} characters.";
        return null;
    }

    /// <summary>Checks the rows of both lists. The message says which one, counting from 1 as the form shows them.</summary>
    public static string? CheckRows(List<CandidateEducationDto>? educations, List<CandidateExperienceDto>? experiences)
    {
        foreach (var (row, n) in (educations ?? []).Select((e, i) => (e, i + 1)))
        {
            if (row.Degree is null || row.Institution is null) return $"Education {n} needs a degree and an institution.";
            if (FirstTooLong(("degree", row.Degree, RowText), ("institution", row.Institution, RowText),
                    ("graduation year", row.GraduationYear, ShortText), ("CGPA", row.Cgpa, ShortText)) is string error)
                return $"Education {n}: {error}";
        }

        foreach (var (row, n) in (experiences ?? []).Select((e, i) => (e, i + 1)))
        {
            if (row.JobTitle is null || row.Company is null) return $"Experience {n} needs a job title and a company.";
            if (FirstTooLong(("job title", row.JobTitle, RowText), ("company", row.Company, RowText),
                    ("duration", row.Duration, Duration), ("description", row.Description, Description)) is string error)
                return $"Experience {n}: {error}";
        }
        return null;
    }
}
