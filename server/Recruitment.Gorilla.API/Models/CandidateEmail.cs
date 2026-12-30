namespace Recruitment.Gorilla.API.Models;

/// <summary>
/// The wording of one email candidates receive (#15). The set is fixed by <c>CandidateEmailTemplates</c>; admins edit
/// the text and choose whether it is on. Off is the default, so nothing leaves the company until someone decides so.
/// </summary>
public class CandidateEmailTemplate
{
    public string Key { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    /// <summary>Plain text with merge tags such as <c>{{candidate_name}}</c>.</summary>
    public string Body { get; set; } = string.Empty;
    /// <summary>On: the "Email the candidate" box starts ticked, and Application Received is sent by itself.</summary>
    public bool Enabled { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public int? UpdatedByUserId { get; set; }
}

/// <summary>
/// One email sent to a candidate (#15). The sending itself is an <see cref="OutboundEmail"/>; this row is the candidate's
/// own record, which outlives it: the outbox is purged after its retention period, and <see cref="Status"/> then holds
/// the final delivery status.
/// </summary>
public class CandidateEmail
{
    public int Id { get; set; }
    public int CandidateId { get; set; }
    public Candidate Candidate { get; set; } = null!;

    /// <summary>The template it came from, or null for a message written from scratch.</summary>
    public string? TemplateKey { get; set; }
    public string ToEmail { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    /// <summary>The text as sent, merge tags filled in.</summary>
    public string Body { get; set; } = string.Empty;

    /// <summary>Final status once the outbox row is gone. Until then the outbox row is the truth.</summary>
    public string Status { get; set; } = OutboundEmailStatus.Pending;
    public DateTime? SentAt { get; set; }
    public long? OutboundEmailId { get; set; }
    public OutboundEmail? OutboundEmail { get; set; }

    /// <summary>The interview an invitation or cancellation is about, and the time it told the candidate.</summary>
    public int? InterviewId { get; set; }
    public DateTime? InterviewStartsAt { get; set; }
    public int? InterviewMinutes { get; set; }

    public int? SentByUserId { get; set; }
    public string SentByName { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
