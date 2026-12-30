namespace Recruitment.Gorilla.API.Models;

/// <summary>
/// One interviewer's evaluation of one interview (unique per interviewer + interview).
/// Editable as a draft; locked once <see cref="IsSubmitted"/> is set.
/// </summary>
public class InterviewEvaluation
{
    public int Id { get; set; }

    public int InterviewId { get; set; }
    public Interview Interview { get; set; } = null!;

    public int InterviewerUserId { get; set; }
    public User InterviewerUser { get; set; } = null!;

    /// <summary>The interviewer's summary (free text).</summary>
    public string? GeneralAssessment { get; set; }

    // One point per line, all optional (#165).
    public string? Strengths { get; set; }
    public string? Concerns { get; set; }
    public string? RedFlags { get; set; }
    public string? NextSteps { get; set; }

    /// <summary>Recommended | Hold | Reject | Other.</summary>
    public string? Recommendation { get; set; }

    /// <summary>Free-text detail, required when <see cref="Recommendation"/> is "Other".</summary>
    public string? RecommendationOther { get; set; }

    /// <summary>Overall rating 1–5.</summary>
    public int? OverallRating { get; set; }

    public bool IsSubmitted { get; set; }
    public DateTime? SubmittedAt { get; set; }

    /// <summary>The rubric it was submitted on. Only a pointer: the scorecard is computed from the snapshot (#165).</summary>
    public int? EvaluationRubricId { get; set; }
    public EvaluationRubric? EvaluationRubric { get; set; }

    /// <summary>
    /// The rubric's structure, weights, gates and bands at the moment of submit (<c>ScorecardSnapshot</c> as JSON), so that
    /// editing a rubric never changes a past scorecard. Null on drafts and on evaluations from before weighted scoring;
    /// those are never backfilled, because nobody knows what their rubric looked like.
    /// </summary>
    public string? ScorecardSnapshotJson { get; set; }
    public int? SnapshotVersion { get; set; }

    // The result at submit, for sorting and filtering in SQL. The scorecard itself is always computed from the snapshot.
    public decimal? ComputedScore { get; set; }
    public string? ComputedBand { get; set; }
    public bool? GatesPassed { get; set; }
    public DateTime? ScoredAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<InterviewEvaluationItem> Items { get; set; } = [];
}
