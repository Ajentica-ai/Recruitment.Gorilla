namespace Recruitment.Gorilla.API.DTOs;

/// <summary>A criterion in the flat list the evaluation form and the report read. <c>SectionName</c> is its domain's name.</summary>
public record RubricCriterionDto(
    int Id,
    int EvaluationRubricId,
    string SectionName,
    string Key,
    string Label,
    string? Hint,
    int SortOrder);

/// <summary><c>CriterionIds</c> are in display order; the criteria themselves are in <see cref="EvaluationRubricDto.Criteria"/>.</summary>
public record RubricDomainDto(
    int Id, string Name, decimal Weight, int SortOrder, decimal? GateMinAverage, string? GateLabel, List<int> CriterionIds);

public record RubricBandDto(string Label, decimal MinScore, bool IsGateFailureCap);

public record EvaluationRubricDto(
    int Id,
    string Name,
    string? Description,
    bool IsDefault,
    bool IsActive,
    int CriteriaCount,
    int AssignedRolesCount,
    List<RubricCriterionDto> Criteria,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    decimal HiringBar,
    decimal StrongThreshold,
    List<RubricDomainDto> Domains,
    List<RubricBandDto> Bands);

public record UpsertRubricCriterionDto(int? Id, string Key, string Label, string? Hint);

/// <summary>Order is the order in the list, for domains and for the criteria in them.</summary>
public record UpsertRubricDomainDto(
    int? Id, string Name, decimal Weight, decimal? GateMinAverage, string? GateLabel, List<UpsertRubricCriterionDto> Criteria);

public record UpsertEvaluationRubricDto(
    string Name,
    string? Description,
    bool IsDefault,
    bool IsActive,
    decimal HiringBar,
    decimal StrongThreshold,
    List<UpsertRubricDomainDto> Domains);
