namespace Recruitment.Gorilla.API.Models;

/// <summary>
/// A customizable evaluation scorecard template. Can be designated as the system default
/// or assigned to specific job openings (RoleAppliedOption).
/// </summary>
public class EvaluationRubric
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsDefault { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>A domain average below this is "Below bar" (#165).</summary>
    public decimal HiringBar { get; set; } = 3.0m;
    /// <summary>A domain average at or above this is "Strong".</summary>
    public decimal StrongThreshold { get; set; } = 3.75m;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<RubricCriterion> Criteria { get; set; } = [];
    public ICollection<RubricDomain> Domains { get; set; } = [];
    public ICollection<RubricBand> Bands { get; set; } = [];
    public ICollection<RoleAppliedOption> RoleAppliedOptions { get; set; } = [];
}
