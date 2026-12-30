namespace Recruitment.Gorilla.API.DTOs;

/// <summary>One domain of a scorecard (#165). <c>Status</c> is BelowBar, MeetsBar or Strong, null when nothing was rated.</summary>
public record ScorecardDomainDto(
    string Name, decimal Weight, int RatedCount, int CriteriaCount, decimal? Average, decimal? Contribution, string? Status,
    decimal? GateMinAverage, string? GateLabel, bool? GatePassed);

/// <summary>A computed score. <c>BandBeforeGates</c> is set only when a failed gate lowered the band.</summary>
public record ScoreDto(
    decimal? Score, string? Band, string? BandBeforeGates, bool? GatesPassed, decimal AssessedWeight, decimal TotalWeight,
    decimal HiringBar, decimal StrongThreshold, List<ScorecardDomainDto> Domains, List<RubricBandDto> Bands);

/// <summary>
/// One interviewer's scorecard. <c>IsLegacy</c> means the evaluation was submitted before weighted scoring: it has its
/// ratings and recommendation, and no score, because the rubric it was given on was not kept.
/// </summary>
public record ScorecardDto(
    int InterviewId, int CandidateId, string CandidateName, string? RoleApplied, DateTime ScheduledAt,
    string? RubricName, bool IsLegacy, ScoreDto? Result, InterviewEvaluationDto Evaluation);

public record ScorecardPreviewRequestDto(List<EvaluationItemDto>? Items);
