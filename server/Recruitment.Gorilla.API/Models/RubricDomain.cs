namespace Recruitment.Gorilla.API.Models;

/// <summary>A weighted group of criteria in a rubric (#165). The weights of a rubric's domains total 100.</summary>
public class RubricDomain
{
    public int Id { get; set; }

    public int EvaluationRubricId { get; set; }
    public EvaluationRubric EvaluationRubric { get; set; } = null!;

    public string Name { get; set; } = string.Empty;
    public decimal Weight { get; set; }
    public int SortOrder { get; set; }

    /// <summary>When set, an average below it fails the gate and caps the result. Owned by the domain, so a gate can never point at one that is gone.</summary>
    public decimal? GateMinAverage { get; set; }
    public string? GateLabel { get; set; }

    public ICollection<RubricCriterion> Criteria { get; set; } = [];
}

/// <summary>A named score range, e.g. "Hire" from 70 (#165).</summary>
public class RubricBand
{
    public int Id { get; set; }

    public int EvaluationRubricId { get; set; }
    public EvaluationRubric EvaluationRubric { get; set; } = null!;

    public string Label { get; set; } = string.Empty;
    public decimal MinScore { get; set; }
    public int SortOrder { get; set; }
    /// <summary>The best band a candidate with a failed gate can get.</summary>
    public bool IsGateFailureCap { get; set; }

    /// <summary>The bands every new rubric starts with. The migration gives existing rubrics the same ones.</summary>
    public static List<RubricBand> Defaults() =>
    [
        new() { Label = "Strong Hire", MinScore = 80, SortOrder = 1 },
        new() { Label = "Hire", MinScore = 70, SortOrder = 2 },
        new() { Label = "Lean Hire", MinScore = 60, SortOrder = 3, IsGateFailureCap = true },
        new() { Label = "Lean No Hire", MinScore = 50, SortOrder = 4 },
        new() { Label = "No Hire", MinScore = 0, SortOrder = 5 },
    ];
}
