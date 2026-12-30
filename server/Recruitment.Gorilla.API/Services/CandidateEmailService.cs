using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Recruitment.Gorilla.API.Data;
using Recruitment.Gorilla.API.DTOs;
using Recruitment.Gorilla.API.Models;
using Recruitment.Gorilla.API.Services.Background;

namespace Recruitment.Gorilla.API.Services;

/// <summary>
/// Emails to candidates (#15): the editable templates, the log on the candidate page, one-off messages, and the
/// triggers. Sending goes through the outbox, so retries and the delivery log are shared with every other email.
///
/// The <c>On...</c> methods run after the change they report has been saved, and never throw: a problem with an email
/// must not fail or undo a status change. Callers check access to the candidate first.
/// </summary>
public class CandidateEmailService(
    AppDbContext db, IEmailSettingsResolver settings, EmailOutboxService outbox, AuditService audit, CurrentUser currentUser,
    ILogger<CandidateEmailService> logger, IEmailOutboxSignal? signal = null)
{
    private const string FallbackRole = "the position";

    // ----- Templates -----

    public async Task<CandidateEmailTemplatesDto> GetTemplatesAsync()
    {
        var rows = await db.CandidateEmailTemplates.AsNoTracking().ToDictionaryAsync(t => t.Key);
        var templates = CandidateEmailTemplates.All
            .Where(d => rows.ContainsKey(d.Key))
            .Select(d => new CandidateEmailTemplateDto(
                d.Key, d.Name, d.When, d.Tags, rows[d.Key].Subject, rows[d.Key].Body, rows[d.Key].Enabled, rows[d.Key].UpdatedAt))
            .ToList();
        return new CandidateEmailTemplatesDto(templates, await DeliveryWarningAsync());
    }

    public async Task<(bool NotFound, string? Error)> SaveTemplateAsync(string key, UpsertCandidateEmailTemplateDto dto)
    {
        var definition = CandidateEmailTemplates.Find(key);
        var row = definition is null ? null : await db.CandidateEmailTemplates.FindAsync(key);
        if (row is null) return (true, null);
        if (CandidateEmailTemplates.Validate(definition!, dto.Subject, dto.Body) is string error) return (false, error);

        var wasEnabled = row.Enabled;
        row.Subject = CandidateEmailTemplates.OneLine(dto.Subject);
        row.Body = dto.Body.Trim();
        row.Enabled = dto.Enabled;
        row.UpdatedAt = DateTime.UtcNow;
        row.UpdatedByUserId = currentUser.UserId;
        await db.SaveChangesAsync();

        await audit.RecordAsync("Config.CandidateEmailTemplateUpdated", "CandidateEmailTemplate", null,
            $"Updated the '{definition!.Name}' candidate email" +
            (wasEnabled == dto.Enabled ? "" : dto.Enabled ? " and switched it on" : " and switched it off"));
        return (false, null);
    }

    /// <summary>Which templates the recruiter's screens can offer, without the texts.</summary>
    public async Task<List<CandidateEmailOptionDto>> GetOptionsAsync()
    {
        var enabled = await db.CandidateEmailTemplates.Where(t => t.Enabled).Select(t => t.Key).ToListAsync();
        return CandidateEmailTemplates.All.Select(d => new CandidateEmailOptionDto(d.Key, d.Name, enabled.Contains(d.Key), d.Statuses)).ToList();
    }

    /// <summary>Tells an admin when the configured provider cannot reach people outside the company.</summary>
    private async Task<string?> DeliveryWarningAsync()
    {
        try
        {
            var options = await settings.ResolveAsync();
            if (options.Provider == EmailProviders.HttpApi)
                return string.IsNullOrWhiteSpace(options.Api.AllowedRecipientDomains)
                    ? null
                    : $"The Notification API only delivers to {options.Api.AllowedRecipientDomains}, so emails to other addresses will fail. Use an SMTP server to reach candidates.";
            return string.IsNullOrWhiteSpace(options.Smtp.Host) || string.IsNullOrWhiteSpace(options.Smtp.FromAddress)
                ? "No email server is set up yet, so these emails will fail. A Super Admin can add one under Email."
                : null;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not read the email settings.");
            return null;
        }
    }

    // ----- Log and one-off messages -----

    public async Task<List<CandidateEmailDto>> GetLogAsync(int candidateId)
    {
        var rows = await db.CandidateEmails.AsNoTracking()
            .Where(e => e.CandidateId == candidateId)
            .OrderByDescending(e => e.CreatedAt).ThenByDescending(e => e.Id)
            .Select(e => new
            {
                Email = e,
                Status = e.OutboundEmail != null ? e.OutboundEmail.Status : e.Status,
                SentAt = e.OutboundEmail != null ? e.OutboundEmail.SentAt : e.SentAt,
            })
            .ToListAsync();

        // Only the newest message about an interview may be sent again: an older one names a time that has changed.
        var newestPerInterview = rows.Where(r => r.Email.InterviewId != null)
            .GroupBy(r => r.Email.InterviewId).Select(g => g.First().Email.Id).ToHashSet();

        return rows.Select(r => new CandidateEmailDto(
            r.Email.Id, r.Email.TemplateKey, CandidateEmailTemplates.Find(r.Email.TemplateKey)?.Name,
            r.Email.ToEmail, r.Email.Subject, r.Email.Body, r.Status, r.Email.SentByName, r.Email.CreatedAt, r.SentAt,
            CanResend: r.Email.OutboundEmailId != null
                && r.Status is OutboundEmailStatus.Failed or OutboundEmailStatus.Unknown
                && (r.Email.InterviewId is null || newestPerInterview.Contains(r.Email.Id)))).ToList();
    }

    public async Task<(bool NotFound, string? Error)> ResendAsync(int candidateId, int emailId)
    {
        var email = (await GetLogAsync(candidateId)).FirstOrDefault(e => e.Id == emailId);
        if (email is null) return (true, null);
        if (!email.CanResend) return (false, "This email can't be sent again. Write a new one instead.");

        var outboundId = await db.CandidateEmails.Where(e => e.Id == emailId).Select(e => e.OutboundEmailId).SingleAsync();
        var (_, notFound, error) = await outbox.ResendAsync(outboundId!.Value);
        return (notFound, error);
    }

    /// <summary>A template filled in for this candidate, to edit before sending. An error when it needs an interview and none is ahead.</summary>
    public async Task<(CandidateEmailDraftDto? Draft, string? Error)> RenderAsync(int candidateId, string key)
    {
        var template = await db.CandidateEmailTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Key == key);
        var candidate = await LoadAsync(candidateId);
        if (template is null || candidate is null) return (null, "That template does not exist.");

        Interview? interview = null;
        if (key == CandidateEmailTemplates.InterviewInvitation)
        {
            interview = await UpcomingInterviewAsync(candidateId);
            if (interview is null) return (null, "This candidate has no upcoming interview to invite them to.");
        }
        else if (key == CandidateEmailTemplates.InterviewCancelled)
        {
            return (null, "This email is sent when an interview is cancelled.");
        }

        var taskDetails = key == CandidateEmailTemplates.TechnicalAssessment
            ? await db.StatusHistories.Where(s => s.CandidateId == candidateId && s.TaskDetails != null)
                .OrderByDescending(s => s.ChangedAt).Select(s => s.TaskDetails).FirstOrDefaultAsync()
            : null;
        var (subject, body) = Fill(template, Values(candidate, candidate.CurrentStatus, taskDetails, interview?.ScheduledAt, interview?.DurationMinutes));
        return (new CandidateEmailDraftDto(subject, body), null);
    }

    /// <summary>Sends a message a recruiter wrote or edited.</summary>
    public async Task<string?> SendAsync(int candidateId, SendCandidateEmailDto dto)
    {
        if (CandidateEmailTemplates.ValidateText(dto.Subject, dto.Body) is string error) return error;
        if (dto.TemplateKey is not null && CandidateEmailTemplates.Find(dto.TemplateKey) is null) return "That template does not exist.";

        var candidate = await LoadAsync(candidateId);
        if (candidate is null || !EmailFormat.IsValid(candidate.Email)) return "This candidate has no valid email address.";

        Interview? interview = null;
        if (dto.TemplateKey == CandidateEmailTemplates.InterviewInvitation)
        {
            interview = await UpcomingInterviewAsync(candidateId);
            if (interview is null) return "This candidate has no upcoming interview to invite them to.";
        }

        await QueueAsync(candidate, dto.TemplateKey, CandidateEmailTemplates.OneLine(dto.Subject), dto.Body.Trim(), interview,
            interview is null ? null : await InviteAsync(candidate, interview, interview.ScheduledAt, cancelled: false));
        return null;
    }

    // ----- Triggers -----

    /// <summary>A candidate was created. Sent only when the template is on: there is no box to tick at this point.</summary>
    public Task OnCandidateCreatedAsync(int candidateId) => Safely(candidateId, async () =>
    {
        if (await db.CandidateEmailTemplates.AnyAsync(t => t.Key == CandidateEmailTemplates.ApplicationReceived && t.Enabled))
            await SendTemplateAsync(candidateId, CandidateEmailTemplates.ApplicationReceived);
    });

    /// <summary>A status was added and the recruiter ticked "Email the candidate".</summary>
    public Task OnStatusAddedAsync(int candidateId, StatusChangeDto change, int? interviewId) => Safely(candidateId, async () =>
    {
        var key = CandidateEmailTemplates.ForStatus(change.Status);
        Interview? interview = null;
        if (key == CandidateEmailTemplates.InterviewInvitation)
        {
            interview = interviewId is int id ? await db.Interviews.FindAsync(id) : null;
            // Nobody is invited to an interview that has already taken place (#263).
            if (interview is null || interview.ScheduledAt <= DateTime.UtcNow) return;
        }
        await SendTemplateAsync(candidateId, key, interview, status: change.Status, taskDetails: change.TaskDetails);
    });

    /// <summary>
    /// An interview was changed. A candidate who was invited hears about it when the time or length they were told is no
    /// longer right; one who was never invited is not contacted.
    /// </summary>
    public Task OnInterviewRescheduledAsync(int candidateId, int interviewId) => Safely(candidateId, async () =>
    {
        var interview = await db.Interviews.FindAsync(interviewId);
        var told = await LastInvitationAsync(interviewId);
        if (interview is null || told is null || interview.ScheduledAt <= DateTime.UtcNow) return;
        if (told.InterviewStartsAt == interview.ScheduledAt && told.InterviewMinutes == interview.DurationMinutes) return;
        await SendTemplateAsync(candidateId, CandidateEmailTemplates.InterviewInvitation, interview, updated: true);
    });

    /// <summary>An interview was cancelled. Only a candidate who was invited, and only while it is still ahead.</summary>
    public Task OnInterviewCancelledAsync(int candidateId, int interviewId) => Safely(candidateId, async () =>
    {
        var interview = await db.Interviews.FindAsync(interviewId);
        if (interview is null || await LastInvitationAsync(interviewId) is null || interview.ScheduledAt <= DateTime.UtcNow) return;
        await SendTemplateAsync(candidateId, CandidateEmailTemplates.InterviewCancelled, interview);
    });

    private async Task Safely(int candidateId, Func<Task> send)
    {
        try
        {
            await send();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not queue an email to candidate {CandidateId}.", candidateId);
        }
    }

    // ----- Building blocks -----

    private async Task SendTemplateAsync(
        int candidateId, string key, Interview? interview = null, string? status = null, string? taskDetails = null, bool updated = false)
    {
        var candidate = await LoadAsync(candidateId);
        var template = await db.CandidateEmailTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Key == key);
        if (candidate is null || template is null) return;
        if (!EmailFormat.IsValid(candidate.Email))
        {
            logger.LogWarning("Candidate {CandidateId} was not emailed: no valid email address.", candidateId);
            return;
        }

        var (subject, body) = Fill(template, Values(candidate, status, taskDetails, interview?.ScheduledAt, interview?.DurationMinutes));
        if (updated)
        {
            subject = CandidateEmailTemplates.OneLine($"Updated: {subject}");
            body = $"The time of your interview has changed. These are the new details.\n\n{body}";
        }

        var cancelled = key == CandidateEmailTemplates.InterviewCancelled;
        await QueueAsync(candidate, key, subject, body, interview,
            interview is null ? null : await InviteAsync(candidate, interview, interview.ScheduledAt, cancelled));
    }

    private async Task QueueAsync(
        CandidateInfo candidate, string? key, string subject, string body, Interview? interview, CalendarAttachment? calendar)
    {
        var now = DateTime.UtcNow;
        db.CandidateEmails.Add(new CandidateEmail
        {
            CandidateId = candidate.Id,
            TemplateKey = key,
            ToEmail = candidate.Email,
            Subject = subject,
            Body = body,
            InterviewId = interview?.Id,
            InterviewStartsAt = interview?.ScheduledAt,
            InterviewMinutes = interview?.DurationMinutes,
            SentByUserId = currentUser.UserId,
            SentByName = currentUser.Name ?? "System",
            CreatedAt = now,
            OutboundEmail = new OutboundEmail
            {
                ToEmail = candidate.Email,
                ToName = candidate.FullName,
                Subject = subject,
                HtmlBody = CandidateEmailTemplates.ToHtml(body),
                CalendarFileName = calendar?.FileName,
                CalendarContent = calendar?.Content,
                CalendarMethod = calendar?.Method,
                CreatedAt = now,
                UpdatedAt = now,
                NextAttemptAt = now,
            },
        });
        await db.SaveChangesAsync();
        signal?.Notify();

        await audit.RecordAsync("Candidate.Emailed", "Candidate", candidate.Id,
            $"Emailed candidate #{candidate.Id}: {CandidateEmailTemplates.Find(key)?.Name ?? "one-off message"}");
    }

    private static (string Subject, string Body) Fill(CandidateEmailTemplate template, IReadOnlyDictionary<string, string> values) =>
        (CandidateEmailTemplates.OneLine(CandidateEmailTemplates.Fill(template.Subject, values)),
         CandidateEmailTemplates.Fill(template.Body, values));

    private Dictionary<string, string> Values(
        CandidateInfo candidate, string? status, string? taskDetails, DateTime? interviewAt, int? minutes) => new()
    {
        ["candidate_name"] = candidate.FullName,
        ["role_title"] = candidate.Role ?? FallbackRole,
        ["recruiter_name"] = currentUser.Name ?? "The recruitment team",
        ["status"] = status ?? string.Empty,
        ["task_details"] = taskDetails?.Trim() ?? string.Empty,
        // Labelled UTC, like every other email: the message cannot know the reader's time zone. The attached
        // invite shows the time in the reader's own.
        ["interview_datetime"] = interviewAt is DateTime at
            ? at.ToUniversalTime().ToString("dddd, dd MMM yyyy, HH:mm", CultureInfo.InvariantCulture) + " UTC"
            : string.Empty,
        ["interview_duration"] = minutes is int m ? $"{m} minutes" : string.Empty,
    };

    /// <summary>The candidate's own invite. It carries no address of the internal app.</summary>
    private async Task<CalendarAttachment> InviteAsync(CandidateInfo candidate, Interview interview, DateTime startsAt, bool cancelled)
    {
        string? organizer = null;
        if (cancelled)
        {
            var from = (await settings.ResolveAsync()).Smtp.FromAddress;
            organizer = string.IsNullOrWhiteSpace(from) ? null : from;
        }
        return CalendarInvite.Build(new InterviewInviteDetails(
            interview.Id, candidate.FullName, candidate.Role, startsAt, interview.DurationMinutes,
            InterviewUrl: string.Empty, interview.CalendarSequence, organizer), cancelled);
    }

    private Task<CandidateEmail?> LastInvitationAsync(int interviewId) =>
        db.CandidateEmails.AsNoTracking()
            .Where(e => e.InterviewId == interviewId && e.TemplateKey == CandidateEmailTemplates.InterviewInvitation)
            .OrderByDescending(e => e.Id).FirstOrDefaultAsync();

    private Task<Interview?> UpcomingInterviewAsync(int candidateId) =>
        db.Interviews
            .Where(i => i.CandidateId == candidateId && i.Status != InterviewStatuses.Cancelled && i.ScheduledAt > DateTime.UtcNow)
            .OrderBy(i => i.ScheduledAt).FirstOrDefaultAsync();

    private sealed record CandidateInfo(int Id, string FullName, string Email, string? Role, string CurrentStatus);

    private Task<CandidateInfo?> LoadAsync(int candidateId) =>
        db.Candidates.Where(c => c.Id == candidateId)
            .Select(c => new CandidateInfo(c.Id, c.FullName, c.Email,
                c.RoleAppliedOption != null ? c.RoleAppliedOption.Name : c.AppliedRole, c.CurrentStatus))
            .FirstOrDefaultAsync();
}
