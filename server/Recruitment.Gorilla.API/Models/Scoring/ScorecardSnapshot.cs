using System.Text.Json;
using System.Text.Json.Serialization;

namespace Recruitment.Gorilla.API.Models.Scoring;

/// <summary>
/// The rubric as it was when an evaluation was submitted (#165), stored as JSON on the evaluation so that later edits to
/// the rubric cannot change a past scorecard.
///
/// This is a file format, not a DTO. Every member names its JSON property, so renaming a C# property can never stop an
/// old snapshot from loading. Do not change or remove a name; add optional members, or a new version.
/// </summary>
public sealed record ScorecardSnapshot(
    [property: JsonPropertyName("version")] int Version,
    [property: JsonPropertyName("rubricId")] int RubricId,
    [property: JsonPropertyName("rubricName")] string RubricName,
    [property: JsonPropertyName("hiringBar")] decimal HiringBar,
    [property: JsonPropertyName("strongThreshold")] decimal StrongThreshold,
    [property: JsonPropertyName("domains")] IReadOnlyList<SnapshotDomain> Domains,
    [property: JsonPropertyName("bands")] IReadOnlyList<SnapshotBand> Bands)
{
    public const int CurrentVersion = 1;

    public string ToJson() => JsonSerializer.Serialize(this);

    /// <summary>Reads a stored snapshot, or null when there is none, it is from a newer version, or it cannot be read.</summary>
    public static ScorecardSnapshot? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var snapshot = JsonSerializer.Deserialize<ScorecardSnapshot>(json);
            return snapshot is { Version: > 0 and <= CurrentVersion, Domains: not null, Bands: not null } ? snapshot : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <param name="GateMinAverage">When set, an average below it is a failed gate, which caps the band.</param>
public sealed record SnapshotDomain(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("weight")] decimal Weight,
    [property: JsonPropertyName("gateMinAverage")] decimal? GateMinAverage,
    [property: JsonPropertyName("gateLabel")] string? GateLabel,
    [property: JsonPropertyName("criteria")] IReadOnlyList<SnapshotCriterion> Criteria);

public sealed record SnapshotCriterion(
    [property: JsonPropertyName("key")] string Key,
    [property: JsonPropertyName("label")] string Label);

/// <param name="IsGateFailureCap">The best band a candidate with a failed gate can get.</param>
public sealed record SnapshotBand(
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("minScore")] decimal MinScore,
    [property: JsonPropertyName("isGateFailureCap")] bool IsGateFailureCap);
