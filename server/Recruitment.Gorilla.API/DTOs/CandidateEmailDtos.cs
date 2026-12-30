namespace Recruitment.Gorilla.API.DTOs;

/// <summary>One editable candidate email (#15). <c>Tags</c> are the merge tags it may use, without the braces.</summary>
public record CandidateEmailTemplateDto(
    string Key, string Name, string When, IReadOnlyList<string> Tags, string Subject, string Body, bool Enabled, DateTime UpdatedAt);

/// <summary><c>DeliveryWarning</c> says why candidates cannot be reached with the current email settings, if so.</summary>
public record CandidateEmailTemplatesDto(List<CandidateEmailTemplateDto> Templates, string? DeliveryWarning);

public record UpsertCandidateEmailTemplateDto(string Subject, string Body, bool Enabled);

/// <summary>A template a recruiter can use. <c>Enabled</c> decides whether "Email the candidate" starts ticked.</summary>
public record CandidateEmailOptionDto(string Key, string Name, bool Enabled, IReadOnlyList<string> Statuses);

/// <summary>A row of the candidate's email log.</summary>
public record CandidateEmailDto(
    int Id, string? TemplateKey, string? TemplateName, string ToEmail, string Subject, string Body, string Status,
    string SentByName, DateTime CreatedAt, DateTime? SentAt, bool CanResend);

/// <summary>A template filled in for one candidate, ready to edit.</summary>
public record CandidateEmailDraftDto(string Subject, string Body);

public record SendCandidateEmailDto(string? TemplateKey, string Subject, string Body);
