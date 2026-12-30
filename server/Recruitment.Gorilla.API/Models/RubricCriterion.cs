namespace Recruitment.Gorilla.API.Models;

/// <summary>
/// A single evaluation criterion within a custom rubric scorecard.
/// Belongs to a weighted domain (e.g. "Technical Skills & Job Knowledge").
/// </summary>
public class RubricCriterion
{
    public int Id { get; set; }

    public int EvaluationRubricId { get; set; }
    public EvaluationRubric EvaluationRubric { get; set; } = null!;

    public int RubricDomainId { get; set; }
    public RubricDomain Domain { get; set; } = null!;

    /// <summary>Unique in the whole rubric, not only in its domain: ratings are stored by key alone.</summary>
    public string Key { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string? Hint { get; set; }
    /// <summary>Order within its domain.</summary>
    public int SortOrder { get; set; }
}
