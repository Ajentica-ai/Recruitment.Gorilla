using Microsoft.EntityFrameworkCore;
using Recruitment.Gorilla.API.Data;
using Recruitment.Gorilla.API.DTOs;
using Recruitment.Gorilla.API.Models;

namespace Recruitment.Gorilla.API.Services;

/// <summary>The candidate's status changed between checking a move and making it (#276). A 409.</summary>
public class StatusConflictException() : Exception("This candidate's status has just changed. Check the current status and try again.");

public class CandidateService(
    AppDbContext db, IWebHostEnvironment env, NotificationService notificationService, IConfiguration config,
    PanelAutoShareService panelAutoShare, EmployeeDirectoryService? directory = null, ILogger<CandidateService>? logger = null)
{
    private const string Uploaded = "Uploaded";
    private const string TechnicalAssessment = "Technical Assessment";
    private const string SubmissionReceived = "Submission Received";
    private const string CodeReview = "Code Review";
    private const string InterviewScheduled = "Interview Scheduled";
    private const string InterviewCompleted = "Interview Completed";
    private const string Recommended = "Recommended";
    private const string OfferPreparation = "Offer Preparation";
    private const string OfferExtended = "Offer Extended";
    private const string OfferAccepted = "Offer Accepted";
    private const string OfferDeclined = "Offer Declined";
    private const string Hired = "Hired";
    private const string Reject = "Reject";
    private const string Discontinued = "Discontinued";

    /// <summary>
    /// Restricts a candidate query to those a non-admin caller may access: candidates they own,
    /// OR candidates whose applied-for role lists them as an assigned recruiter. A null
    /// <paramref name="accessUserId"/> means no restriction (Admin+).
    /// </summary>
    private static IQueryable<Candidate> ApplyAccess(IQueryable<Candidate> query, int? accessUserId) =>
        accessUserId is int uid
            ? query.Where(c => c.OwnerUserId == uid ||
                               (c.RoleAppliedOption != null &&
                                c.RoleAppliedOption.Recruiters.Any(rr => rr.UserId == uid)))
            : query;

    /// <summary>Whether the given user is an assigned recruiter of the given job opening.</summary>
    private Task<bool> IsAssignedToRoleAsync(int roleId, int uid) =>
        db.RoleAppliedOptions.AnyAsync(r => r.Id == roleId && r.Recruiters.Any(rr => rr.UserId == uid));

    /// <summary>The most candidates one list response carries (#196). Without it <c>pageSize=1000000</c> returned
    /// the caller's whole candidate set, the entire table for an Admin.</summary>
    public const int MaxPageSize = 200;

    /// <summary>The highest page number honoured. With <see cref="MaxPageSize"/> it keeps <c>(page - 1) * pageSize</c>
    /// far inside an int, so a huge page is an empty page, not an overflow into a negative Skip.</summary>
    public const int MaxPage = 1_000_000;

    public async Task<PagedResult<CandidateListItemDto>> GetAllAsync(
        CandidateListQuery q, int? ownerUserId = null)
    {
        var query = ApplyAccess(db.Candidates.AsQueryable(), ownerUserId);

        if (CandidateSearch.Parse(q.Search) is SearchNode search)
            query = query.Where(CandidateSearch.ToPredicate(search));

        if (!string.IsNullOrWhiteSpace(q.Status))
            query = query.Where(c => c.CurrentStatus == q.Status);

        if (q.RoleId is int rid)
            query = query.Where(c => c.RoleAppliedOptionId == rid);

        if (!string.IsNullOrWhiteSpace(q.Batch))
            query = query.Where(c => c.BatchName == q.Batch || c.BatchId == q.Batch);

        // ANY-of: candidates having at least one of the selected skills.
        if (q.SkillIds is { Count: > 0 })
            query = query.Where(c => c.CandidateSkills.Any(cs => q.SkillIds.Contains(cs.SkillOptionId)));

        if (q.ReferredOnly)
            query = query.Where(c => c.IsReferred);

        // Pipeline bucket — the same definitions the dashboard KPI tiles count,
        // so a tile and the list it links to always agree.
        query = q.Bucket switch
        {
            CandidateBuckets.Recommended =>
                query.Where(c => CandidateBuckets.PositiveTerminal.Contains(c.CurrentStatus)),
            CandidateBuckets.Rejected =>
                query.Where(c => CandidateBuckets.NegativeTerminal.Contains(c.CurrentStatus)),
            // Anything not yet terminal, either way.
            CandidateBuckets.InProcess =>
                query.Where(c => !CandidateBuckets.PositiveTerminal.Contains(c.CurrentStatus)
                              && !CandidateBuckets.NegativeTerminal.Contains(c.CurrentStatus)),
            CandidateBuckets.Hired =>
                query.Where(c => CandidateBuckets.HiredStatuses.Contains(c.CurrentStatus)),
            CandidateBuckets.Offers =>
                query.Where(c => CandidateBuckets.OfferStatuses.Contains(c.CurrentStatus)),
            CandidateBuckets.NewThisWeek =>
                query.Where(c => c.CreatedAt >= DateTime.UtcNow.AddDays(-CandidateBuckets.NewWindowDays)),
            _ => query,
        };

        // Whitelisted sort — unknown values fall back to newest-first.
        var desc = q.Dir != "asc";
        query = q.Sort switch
        {
            "name" => desc ? query.OrderByDescending(c => c.FullName) : query.OrderBy(c => c.FullName),
            "status" => desc ? query.OrderByDescending(c => c.CurrentStatus) : query.OrderBy(c => c.CurrentStatus),
            _ => desc ? query.OrderByDescending(c => c.CreatedAt) : query.OrderBy(c => c.CreatedAt),
        };

        // Out-of-range paging is clamped, not rejected: page 0 used to be a negative Skip and a 500 (#196). The
        // response carries the values actually applied, so a caller can see it was clamped.
        var page = Math.Clamp(q.Page, 1, MaxPage);
        var pageSize = Math.Clamp(q.PageSize, 1, MaxPageSize);

        var total = await query.CountAsync();
        var items = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(c => new CandidateListItemDto(
                c.Id, c.FullName, c.Email, c.Phone,
                c.CurrentTitle,
                c.RoleAppliedOption != null ? c.RoleAppliedOption.Name : c.AppliedRole,
                c.CurrentStatus, c.CreatedAt,
                c.SourceOption != null ? c.SourceOption.Name : null,
                c.UpdatedAt,
                c.BatchName))
            .ToListAsync();

        return new PagedResult<CandidateListItemDto>(items, total, page, pageSize);
    }

    public async Task<List<string>> GetCandidateBatchesAsync(int? ownerUserId = null)
    {
        var query = ApplyAccess(db.Candidates.AsQueryable(), ownerUserId);
        return await query
            .Where(c => !string.IsNullOrEmpty(c.BatchName))
            .Select(c => c.BatchName!)
            .Distinct()
            .OrderBy(b => b)
            .ToListAsync();
    }

    public async Task<CandidateDetailDto?> GetByIdAsync(int id, int? ownerUserId = null)
    {
        var query = db.Candidates
            .Include(x => x.CVFiles)
            .Include(x => x.StatusHistories.OrderByDescending(s => s.ChangedAt))
            .Include(x => x.RoleAppliedOption)
            .Include(x => x.SourceOption)
            .Include(x => x.CandidateSkills).ThenInclude(cs => cs.SkillOption)
            .Include(x => x.Interviews).ThenInclude(i => i.Interviewers).ThenInclude(ii => ii.User)
            .Include(x => x.Interviews).ThenInclude(i => i.Tags).ThenInclude(t => t.InterviewTypeOption)
            .Include(x => x.Interviews).ThenInclude(i => i.Evaluations).ThenInclude(e => e.InterviewerUser)
            .Include(x => x.Interviews).ThenInclude(i => i.Events)
            .Include(x => x.Educations)
            .Include(x => x.Experiences)
            .AsSplitQuery();

        var c = await ApplyAccess(query, ownerUserId).FirstOrDefaultAsync(x => x.Id == id);

        if (c is null) return null;

        return MapToDetail(c);
    }

    /// <summary>The candidate's name when the caller can access them, else null. A scope check that also needs
    /// the name (for an audit line) without loading the whole detail graph.</summary>
    public async Task<string?> GetFullNameIfAccessibleAsync(int id, int? ownerUserId = null) =>
        await ApplyAccess(db.Candidates, ownerUserId)
            .Where(c => c.Id == id)
            .Select(c => c.FullName)
            .FirstOrDefaultAsync();

    /// <summary>
    /// A candidate's current status, scoped the same way as <see cref="GetByIdAsync"/> but
    /// without the detail query's joins, for callers (like the next-status-options lookup) that
    /// only need to know the candidate is in scope and what status it's at. Null when the
    /// candidate doesn't exist or is out of the caller's access scope.
    /// </summary>
    public async Task<string?> GetCurrentStatusIfAccessibleAsync(int id, int? ownerUserId = null) =>
        await ApplyAccess(db.Candidates, ownerUserId)
            .Where(c => c.Id == id)
            .Select(c => c.CurrentStatus)
            .FirstOrDefaultAsync();

    /// <summary>
    /// Finds a candidate sharing <paramref name="email"/>, if any. The match itself is global
    /// (any email collision counts, regardless of scope - callers still need to know a possible
    /// duplicate exists), but <c>Visible</c> is populated only when <paramref name="accessUserId"/>
    /// may access that candidate, using the same owner/assigned-role predicate as <see cref="ApplyAccess"/>.
    /// A null <paramref name="accessUserId"/> means no restriction (Admin+).
    /// </summary>
    public async Task<(CandidateListItemDto? Visible, bool Exists)> FindDuplicateAsync(string email, int? accessUserId)
    {
        if (string.IsNullOrWhiteSpace(email)) return (null, false);

        var match = await db.Candidates
            .Where(c => c.Email == email)
            .OrderBy(c => c.Id)
            .Select(c => new
            {
                Dto = new CandidateListItemDto(
                    c.Id, c.FullName, c.Email, c.Phone,
                    c.CurrentTitle,
                    c.RoleAppliedOption != null ? c.RoleAppliedOption.Name : c.AppliedRole,
                    c.CurrentStatus, c.CreatedAt,
                    c.SourceOption != null ? c.SourceOption.Name : null,
                    c.UpdatedAt),
                c.OwnerUserId,
                IsAssignedRecruiter = c.RoleAppliedOption != null &&
                    c.RoleAppliedOption.Recruiters.Any(rr => rr.UserId == accessUserId),
            })
            .FirstOrDefaultAsync();

        if (match is null) return (null, false);

        var visible = accessUserId is null || match.OwnerUserId == accessUserId || match.IsAssignedRecruiter;
        return (visible ? match.Dto : null, true);
    }

    /// <summary>Distinct non-empty applied roles, for the role suggestions dropdown.</summary>
    public async Task<List<string>> GetDistinctRolesAsync() =>
        await db.Candidates
            .Where(c => c.AppliedRole != null && c.AppliedRole != "")
            .Select(c => c.AppliedRole!)
            .Distinct()
            .OrderBy(r => r)
            .ToListAsync();

    /// <summary>
    /// The CV a new candidate points at must be one the caller uploaded. Returns an error message or
    /// null.
    ///
    /// The stored name arrives in the request body, and used to be saved as given. It has to be a name
    /// the server issued (<see cref="UploadPaths.IsStoredName"/>), and it has to belong to a draft in the
    /// caller's own scope: any draft for Admin and above, otherwise only the caller's own uploads. A
    /// non-admin with no user id is refused rather than treated as unscoped. A name already attached to
    /// a candidate is refused too, since deleting either candidate would remove the shared file.
    /// Every refusal gives the same message, so it does not reveal whether another user holds the file.
    /// </summary>
    public async Task<string?> ValidateCvFileAsync(string? storedFileName, bool isPrivileged, int? userId)
    {
        const string invalid = "That CV file is not one you uploaded. Upload the CV again and retry.";

        if (!UploadPaths.IsStoredName(storedFileName)) return invalid;
        if (!isPrivileged && userId is null) return invalid;

        var owned = await db.CandidateDrafts.AnyAsync(d =>
            d.StoredFileName == storedFileName && (isPrivileged || d.UploadedByUserId == userId));
        if (!owned) return invalid;

        var attached = await db.CVFiles.AnyAsync(f => f.StoredFileName == storedFileName);
        return attached ? invalid : null;
    }

    /// <summary>
    /// When a candidate is marked as referred, a reference name and a valid reference
    /// email are required. Returns an error message or null. Used by create and update.
    /// </summary>
    public static string? ValidateReference(bool isReferred, string? referenceName, string? referenceEmail)
    {
        if (!isReferred) return null;

        if (string.IsNullOrWhiteSpace(referenceName) || string.IsNullOrWhiteSpace(referenceEmail))
            return "A referred candidate requires a reference name and a reference email.";

        var referenceNameError = PersonNameValidator.Validate(referenceName, "Reference name");
        if (referenceNameError is not null)
            return referenceNameError;

        if (!EmailFormat.IsValid(referenceEmail))
            return "The reference email is not a valid email address.";

        return null;
    }

    /// <summary>
    /// Validates core candidate fields and that any selected role/skill options exist
    /// and are active. Returns an error message or null. Used by create and update.
    /// </summary>
    public async Task<string?> ValidateCandidateAsync(
        string fullName, string email, int? roleAppliedOptionId, List<int>? skillOptionIds,
        string? relevantExperience, int? sourceOptionId = null)
    {
        var nameError = PersonNameValidator.Validate(fullName, "Full name");
        if (nameError is not null)
            return nameError;

        if (!EmailFormat.IsValid(email))
            return "A valid email address is required.";

        if (string.IsNullOrWhiteSpace(relevantExperience))
            return "Relevant experience is required.";

        if (roleAppliedOptionId is int roleId &&
            !await db.RoleAppliedOptions.AnyAsync(r => r.Id == roleId && r.IsActive))
            return "The selected role is not a valid active option.";

        if (sourceOptionId is int sourceId &&
            !await db.CandidateSourceOptions.AnyAsync(s => s.Id == sourceId && s.IsActive))
            return "The selected source is not a valid active option.";

        if (skillOptionIds is { Count: > 0 })
        {
            var ids = skillOptionIds.Distinct().ToList();
            var validCount = await db.SkillOptions.CountAsync(s => ids.Contains(s.Id) && s.IsActive);
            if (validCount != ids.Count)
                return "One or more selected skills are not valid active options.";
        }

        return null;
    }

    /// <summary>Shown when a candidate would be put into a job opening that is inactive or past its end date.</summary>
    public const string JobOpeningNotOpenError = "The selected job opening is not open.";

    /// <summary>Shown when an edit would give a candidate an email another candidate already uses (#201).</summary>
    public const string DuplicateEmailError = "Another candidate already uses this email address.";

    /// <summary>
    /// False when the job opening is missing, inactive or past its <c>EndDate</c>. Create and an update that moves a
    /// candidate into a different opening check it, as upload and import already do through
    /// <c>CandidateDraftService.ValidateJobOpeningForCallerAsync</c>: a candidate filed straight into an ended opening
    /// was locked from every edit the moment it was saved (#201).
    /// </summary>
    private async Task<bool> IsJobOpeningOpenAsync(int roleId) =>
        await db.RoleAppliedOptions.AnyAsync(r => r.Id == roleId && r.IsActive && r.EndDate >= DateTime.UtcNow);

    public async Task<bool> IsActiveStatusAsync(string status) =>
        await db.StatusOptions.AnyAsync(s => s.IsActive && s.Name == status);

    public async Task<string?> ValidateInitialStatusAsync(CreateCandidateDto dto)
    {
        var isAllowedInitial = await db.StatusOptions
            .AnyAsync(s => s.IsActive && s.IsInitial && s.Name == dto.InitialStatus);
        if (!isAllowedInitial)
            return "Initial status must be an active configured initial status option.";

        if (RequiresComment(dto.InitialStatus) && string.IsNullOrWhiteSpace(dto.InitialStatusComment))
            return $"{dto.InitialStatus} requires a comment.";

        return null;
    }

    /// <summary>
    /// Error string when a candidate's applied-for job opening has ended (its <c>EndDate</c>
    /// has passed) — profile edits and status changes are then locked for everyone until an
    /// Admin extends the End Date. Null when the role is open or the candidate has no role.
    /// </summary>
    private static string? RoleLockError(RoleAppliedOption? role) =>
        role is not null && role.EndDate < DateTime.UtcNow
            ? $"This job opening ('{role.Name}') ended on {role.EndDate:g}. Ask an Admin to extend the End Date before making changes."
            : null;

    /// <summary>Lock error for a candidate's current role (used before profile updates). Null if editable.</summary>
    public async Task<string?> GetRoleLockErrorAsync(int candidateId)
    {
        var candidate = await db.Candidates
            .Include(c => c.RoleAppliedOption)
            .FirstOrDefaultAsync(c => c.Id == candidateId);
        return candidate is null ? null : RoleLockError(candidate.RoleAppliedOption);
    }

    public async Task<string?> ValidateStatusChangeAsync(int candidateId, StatusChangeDto dto, bool canBackdate = false)
    {
        var candidate = await db.Candidates
            .Include(c => c.StatusHistories)
            .Include(c => c.RoleAppliedOption)
            .FirstOrDefaultAsync(c => c.Id == candidateId);

        if (candidate is null) return null;

        if (RoleLockError(candidate.RoleAppliedOption) is string lockError)
            return lockError;

        var transitionAllowed = await db.StatusTransitions.AnyAsync(t =>
            t.IsActive &&
            t.FromStatusOption.IsActive &&
            t.ToStatusOption.IsActive &&
            t.FromStatusOption.Name == candidate.CurrentStatus &&
            t.ToStatusOption.Name == dto.Status);

        if (!transitionAllowed)
            return $"Status cannot move from '{candidate.CurrentStatus}' to '{dto.Status}'.";

        if (RequiresComment(dto.Status) && string.IsNullOrWhiteSpace(dto.Comment))
            return $"{dto.Status} requires a comment.";

        if (CandidateFieldLimits.FirstTooLong(
                ("Task details", dto.TaskDetails, CandidateFieldLimits.StatusText),
                ("Submission link", dto.SubmissionUrl, CandidateFieldLimits.StatusText)) is string tooLong)
            return tooLong;

        if (dto.Status == TechnicalAssessment)
        {
            if (string.IsNullOrWhiteSpace(dto.Comment))
                return "Technical Assessment requires a comment.";
            if (string.IsNullOrWhiteSpace(dto.TaskDetails))
                return "Technical Assessment requires assigned task details.";
        }

        if (dto.Status == SubmissionReceived && string.IsNullOrWhiteSpace(dto.SubmissionUrl))
            return "Submission Received requires a submission link.";

        if (dto.Status == CodeReview && !HasStatus(candidate, SubmissionReceived))
            return "Code Review requires Submission Received to exist in the candidate history.";

        if (dto.Status == InterviewScheduled)
        {
            if (dto.InterviewAt is null)
                return "Interview Scheduled requires interview date/time.";

            // A past time is for a Recruiter or Super Admin only, with the comment as the reason, and not before the
            // candidate was added or reached their current status (#263). A future time skips all of this.
            var interviewAtUtc = dto.InterviewAt.Value.ToUniversalTime();
            if (interviewAtUtc <= DateTime.UtcNow)
            {
                var (createdAt, followsAt, followsName) = await BackdatedInterview.BoundsAsync(
                    db, candidateId, InterviewScheduled, booking: true);
                var backdateError = BackdatedInterview.Check(
                    interviewAtUtc, canBackdate, dto.Comment, createdAt, followsAt, followsName);
                if (backdateError is not null) return backdateError;
                // The comment is also stored as the booking's reason, which is shorter than a comment may be.
                if (CandidateFieldLimits.FirstTooLong(("Reason", dto.Comment, CandidateFieldLimits.StatusText)) is string longReason)
                    return longReason;
            }

            if (dto.InterviewerUserIds is not { Count: > 0 })
                return "Interview Scheduled requires at least one interviewer.";

            var ids = dto.InterviewerUserIds.Distinct().ToList();
            var validCount = await db.Users.CountAsync(u => ids.Contains(u.Id) && u.IsActive);
            if (validCount != ids.Count)
                return "One or more selected interviewers are not valid active users.";

            if (dto.InterviewTypeOptionIds is { Count: > 0 })
            {
                var typeIds = dto.InterviewTypeOptionIds.Distinct().ToList();
                var validTypeCount = await db.InterviewTypeOptions.CountAsync(t => typeIds.Contains(t.Id) && t.IsActive);
                if (validTypeCount != typeIds.Count)
                    return "One or more selected interview types are not valid active options.";
            }
        }

        if (dto.Status == InterviewCompleted)
        {
            if (!HasStatus(candidate, InterviewScheduled))
                return "Interview Completed requires Interview Scheduled to exist in the candidate history.";
            if (string.IsNullOrWhiteSpace(dto.Comment))
                return "Interview Completed requires a comment.";

            var hasSubmittedEvaluation = await db.Interviews
                .Where(i => i.CandidateId == candidateId)
                .OrderByDescending(i => i.CreatedAt)
                .Take(1)
                .SelectMany(i => i.Evaluations)
                .AnyAsync(ev => ev.IsSubmitted);
            if (!hasSubmittedEvaluation)
                return "Interview Completed requires at least one submitted interviewer evaluation.";
        }

        if (dto.Status == Recommended && !HasAnyStatus(candidate, [CodeReview, InterviewCompleted]))
            return "Recommended requires Code Review or Interview Completed to exist in the candidate history.";

        if (dto.Status == Hired && !HasStatus(candidate, OfferAccepted))
            return "Hired requires Offer Accepted to exist in the candidate history.";

        return null;
    }

    /// <summary>
    /// Creates a candidate, owned by <paramref name="ownerUserId"/> (set for every caller,
    /// including Admin+ — this is who created it, not an access scope). A non-admin caller
    /// (<paramref name="scopeUserId"/> set — null for Admin+, same convention as
    /// <see cref="UpdateAsync"/>'s owner scope) may only file the candidate under a role they are
    /// an assigned recruiter of; otherwise <c>Error</c> is set and nothing is saved.
    /// If an existing candidate shares the same email and the caller has not set AllowDuplicate,
    /// <c>DuplicateExists</c> is set and nothing is saved (warn-but-allow). <c>Duplicate</c> itself
    /// carries the existing record only when the caller's own access scope (<paramref name="scopeUserId"/>)
    /// covers it - otherwise the caller learns a duplicate exists but not which candidate it is.
    /// </summary>
    public async Task<(CandidateDetailDto? Created, CandidateListItemDto? Duplicate, bool DuplicateExists, string? Error)> CreateAsync(
        CreateCandidateDto dto, int? ownerUserId, string? changedBy, int? scopeUserId = null)
    {
        dto = dto with { Email = dto.Email.Trim() }; // Validation accepts surrounding spaces; the duplicate check must not miss for them.
        if (scopeUserId is int scopeUid && dto.RoleAppliedOptionId is int newRoleId &&
            !await IsAssignedToRoleAsync(newRoleId, scopeUid))
            return (null, null, false, "You are not assigned to this job opening.");

        if (dto.RoleAppliedOptionId is int createRoleId && !await IsJobOpeningOpenAsync(createRoleId))
            return (null, null, false, JobOpeningNotOpenError);

        if (!dto.AllowDuplicate)
        {
            var (visible, exists) = await FindDuplicateAsync(dto.Email, scopeUserId);
            if (exists)
                return (null, visible, true, null);
        }

        var candidate = new Candidate
        {
            FullName = dto.FullName.Trim(),
            Email = dto.Email,
            Phone = dto.Phone?.Trim(),
            CurrentTitle = dto.CurrentTitle?.Trim(),
            RelevantExperience = dto.RelevantExperience.Trim(),
            Skills = dto.Skills,
            Summary = dto.Summary,
            LinkedInUrl = dto.LinkedInUrl?.Trim(),
            GithubUrl = dto.GithubUrl?.Trim(),
            PortfolioUrl = dto.PortfolioUrl?.Trim(),
            Location = dto.Location?.Trim(),
            LeetCodeUrl = dto.LeetCodeUrl?.Trim(),
            CodeforcesUrl = dto.CodeforcesUrl?.Trim(),
            HackerRankUrl = dto.HackerRankUrl?.Trim(),
            GitLabUrl = dto.GitLabUrl?.Trim(),
            AppliedRole = dto.AppliedRole?.Trim(),
            IsReferred = dto.IsReferred,
            ReferenceName = dto.IsReferred ? dto.ReferenceName?.Trim() : null,
            ReferenceEmail = dto.IsReferred ? dto.ReferenceEmail?.Trim() : null,
            ReferenceEmployeeId = dto.IsReferred ? dto.ReferenceEmployeeId?.Trim() : null,
            ReferenceSource = await ReferenceSourceAsync(directory, dto.IsReferred, dto.ReferenceEmployeeId, dto.ReferenceEmail),
            RoleAppliedOptionId = dto.RoleAppliedOptionId,
            SourceOptionId = dto.SourceOptionId,
            SourceDetail = CleanText(dto.SourceDetail),
            CurrentStatus = dto.InitialStatus,
            OwnerUserId = ownerUserId,
        };

        if (dto.Educations is { Count: > 0 })
        {
            foreach (var ed in dto.Educations)
            {
                candidate.Educations.Add(new CandidateEducation
                {
                    Degree = ed.Degree.Trim(),
                    Institution = ed.Institution.Trim(),
                    GraduationYear = ed.GraduationYear?.Trim(),
                    Cgpa = ed.Cgpa?.Trim()
                });
            }
        }

        if (dto.Experiences is { Count: > 0 })
        {
            foreach (var ex in dto.Experiences)
            {
                candidate.Experiences.Add(new CandidateExperience
                {
                    JobTitle = ex.JobTitle.Trim(),
                    Company = ex.Company.Trim(),
                    Duration = ex.Duration?.Trim(),
                    Description = ex.Description?.Trim()
                });
            }
        }

        foreach (var skillId in (dto.SkillOptionIds ?? []).Distinct())
            candidate.CandidateSkills.Add(new CandidateSkill { SkillOptionId = skillId });

        // The file came through /api/cvupload, which recorded its details on the draft. Those are what
        // the server saw, so they win over the copies in the request body (FileType sets the download's
        // Content-Type, and the size feeds the duplicate check).
        var upload = await db.CandidateDrafts
            .Where(d => d.StoredFileName == dto.StoredFileName)
            .OrderBy(d => d.Id)
            .Select(d => new { d.OriginalFileName, d.FileType, d.FileSizeBytes, d.FileHash, d.RawText })
            .FirstOrDefaultAsync();

        candidate.CVFiles.Add(new CVFile
        {
            OriginalFileName = upload?.OriginalFileName ?? dto.OriginalFileName,
            StoredFileName = dto.StoredFileName,
            FileType = upload?.FileType ?? dto.FileType,
            FileSizeBytes = upload?.FileSizeBytes ?? dto.FileSizeBytes,
            FileHash = upload?.FileHash,
            RawText = upload?.RawText,
        });

        candidate.StatusHistories.Add(new StatusHistory
        {
            Status = dto.InitialStatus,
            Comment = dto.InitialStatusComment,
            ChangedBy = changedBy ?? dto.ChangedBy ?? "Unknown",
        });

        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();

        // Reload with role/skill navigations for a complete detail response.
        return ((await GetByIdAsync(candidate.Id))!, null, false, null);
    }

    public async Task<CvFileResult?> GetCvFileAsync(int candidateId, int fileId)
    {
        var file = await db.CVFiles
            .FirstOrDefaultAsync(f => f.Id == fileId && f.CandidateId == candidateId);

        if (file is null) return null;

        // Contained to the uploads folder, so a stored name can only ever serve an uploaded CV.
        var path = UploadPaths.Resolve(env.ContentRootPath, file.StoredFileName);
        if (path is null || !File.Exists(path)) return null;

        var contentType = file.FileType == "PDF"
            ? "application/pdf"
            : "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

        return new CvFileResult(path, file.OriginalFileName, contentType);
    }

    /// <summary>The text read from a candidate's CV (#14), or null when the candidate has no such file.</summary>
    public async Task<CvTextDto?> GetCvTextAsync(int candidateId, int fileId) =>
        await db.CVFiles
            .Where(f => f.Id == fileId && f.CandidateId == candidateId)
            .Select(f => new CvTextDto(f.RawText))
            .FirstOrDefaultAsync();

    /// <summary>
    /// Deletes a candidate and its related rows (CVFiles and StatusHistories cascade),
    /// and removes the stored CV files from disk. Returns false if not found.
    /// </summary>
    public async Task<bool> DeleteAsync(int id, int? ownerUserId = null)
    {
        var candidate = await db.Candidates
            .Include(c => c.CVFiles)
            .FirstOrDefaultAsync(c => c.Id == id);

        if (candidate is null) return false;
        if (ownerUserId is int owner && candidate.OwnerUserId != owner) return false;

        var storedNames = candidate.CVFiles.Select(f => f.StoredFileName).Distinct().ToList();

        // The approved draft the candidate came from holds the same personal data, so it goes too (#275). Two candidates
        // approved from one draft before #268 share it: it stays until the last of them is deleted.
        var sourceDrafts = await db.CandidateDrafts
            .Where(d => d.Status == "Approved" && storedNames.Contains(d.StoredFileName) &&
                        !db.CVFiles.Any(f => f.StoredFileName == d.StoredFileName && f.CandidateId != id))
            .ToListAsync();

        db.CandidateDrafts.RemoveRange(sourceDrafts);
        db.Candidates.Remove(candidate);
        await db.SaveChangesAsync();

        // After the rows are gone, so a failed delete never leaves a candidate whose CV is missing.
        foreach (var name in storedNames)
        {
            // Another candidate (#268) or a draft still waiting for review may need it.
            if (await db.CVFiles.AnyAsync(f => f.StoredFileName == name) ||
                await db.CandidateDrafts.AnyAsync(d => d.StoredFileName == name)) continue;

            // Contained to the uploads folder, so deleting a candidate can only remove its own CV.
            var path = UploadPaths.Resolve(env.ContentRootPath, name);
            try
            {
                if (path is not null && File.Exists(path)) File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The candidate is deleted regardless, but the CV is still on disk and somebody has to know.
                logger?.LogWarning(ex, "Could not remove CV file {File} of deleted candidate {Id}.", name, id);
            }
        }
        return true;
    }

    /// <summary>
    /// Updates a candidate. A non-admin caller (<paramref name="ownerUserId"/> set) may only
    /// reassign the candidate to a role they are an assigned recruiter of; this only applies
    /// when <paramref name="dto"/>'s role differs from the candidate's current one, so editing
    /// unrelated fields on a candidate filed under a role the caller isn't assigned to (which
    /// they can reach through ownership or interview assignment) is never blocked by this check.
    /// </summary>
    public async Task<(CandidateDetailDto? Updated, string? Error)> UpdateAsync(
        int id, UpdateCandidateDto dto, int? ownerUserId = null)
    {
        dto = dto with { Email = dto.Email.Trim() };
        var candidate = await ApplyAccess(db.Candidates.Include(x => x.CandidateSkills), ownerUserId)
            .FirstOrDefaultAsync(x => x.Id == id);

        if (candidate is null) return (null, null);

        var previousRoleId = candidate.RoleAppliedOptionId;
        if (ownerUserId is int ownerUid && dto.RoleAppliedOptionId != previousRoleId &&
            dto.RoleAppliedOptionId is int newRoleId &&
            !await IsAssignedToRoleAsync(newRoleId, ownerUid))
            return (null, "You are not assigned to this job opening.");

        // Only a move INTO a different opening is refused. A candidate already in an ended one keeps it, and the
        // controller's role lock decides whether they can be edited at all.
        if (dto.RoleAppliedOptionId is int movedRoleId && movedRoleId != previousRoleId &&
            !await IsJobOpeningOpenAsync(movedRoleId))
            return (null, JobOpeningNotOpenError);

        // Create warns about a duplicate email; an edit used to skip the check entirely. Only a CHANGED email is
        // checked, so saving a candidate whose duplicate already exists is never blocked, and the message names nobody
        // because the caller may not be allowed to see the other candidate.
        if (!dto.AllowDuplicate &&
            !string.Equals(dto.Email, candidate.Email, StringComparison.OrdinalIgnoreCase) &&
            await db.Candidates.AnyAsync(c => c.Id != id && c.Email == dto.Email))
            return (null, DuplicateEmailError);

        candidate.FullName = dto.FullName.Trim();
        candidate.Email = dto.Email;
        candidate.Phone = dto.Phone?.Trim();
        candidate.CurrentTitle = dto.CurrentTitle?.Trim();
        candidate.RelevantExperience = dto.RelevantExperience.Trim();
        candidate.Skills = dto.Skills;
        candidate.Summary = dto.Summary;
        candidate.LinkedInUrl = dto.LinkedInUrl?.Trim();
        candidate.GithubUrl = dto.GithubUrl?.Trim();
        candidate.PortfolioUrl = dto.PortfolioUrl?.Trim();
        candidate.Location = dto.Location?.Trim();
        candidate.LeetCodeUrl = dto.LeetCodeUrl?.Trim();
        candidate.CodeforcesUrl = dto.CodeforcesUrl?.Trim();
        candidate.HackerRankUrl = dto.HackerRankUrl?.Trim();
        candidate.GitLabUrl = dto.GitLabUrl?.Trim();
        candidate.AppliedRole = dto.AppliedRole?.Trim();
        // Asked again only when the referrer changed: editing a phone number while the directory is down must not turn
        // a confirmed referral into an unconfirmed one (#157).
        if (candidate.IsReferred != dto.IsReferred || (dto.IsReferred &&
            (candidate.ReferenceEmployeeId != dto.ReferenceEmployeeId || candidate.ReferenceEmail != dto.ReferenceEmail)))
            candidate.ReferenceSource = await ReferenceSourceAsync(directory, dto.IsReferred, dto.ReferenceEmployeeId, dto.ReferenceEmail);
        candidate.IsReferred = dto.IsReferred;
        candidate.ReferenceName = dto.IsReferred ? dto.ReferenceName?.Trim() : null;
        candidate.ReferenceEmail = dto.IsReferred ? dto.ReferenceEmail?.Trim() : null;
        candidate.ReferenceEmployeeId = dto.IsReferred ? dto.ReferenceEmployeeId?.Trim() : null;
        candidate.RoleAppliedOptionId = dto.RoleAppliedOptionId;
        candidate.SourceOptionId = dto.SourceOptionId;
        candidate.SourceDetail = CleanText(dto.SourceDetail);
        candidate.UpdatedAt = DateTime.UtcNow;

        if (dto.Educations != null)
        {
            await db.Entry(candidate).Collection(c => c.Educations).LoadAsync();
            candidate.Educations.Clear();
            foreach (var ed in dto.Educations)
            {
                candidate.Educations.Add(new CandidateEducation
                {
                    Degree = ed.Degree.Trim(),
                    Institution = ed.Institution.Trim(),
                    GraduationYear = ed.GraduationYear?.Trim(),
                    Cgpa = ed.Cgpa?.Trim()
                });
            }
        }

        if (dto.Experiences != null)
        {
            await db.Entry(candidate).Collection(c => c.Experiences).LoadAsync();
            candidate.Experiences.Clear();
            foreach (var ex in dto.Experiences)
            {
                candidate.Experiences.Add(new CandidateExperience
                {
                    JobTitle = ex.JobTitle.Trim(),
                    Company = ex.Company.Trim(),
                    Duration = ex.Duration?.Trim(),
                    Description = ex.Description?.Trim()
                });
            }
        }

        // Replace the candidate's skills with the new selection.
        var newSkillIds = (dto.SkillOptionIds ?? []).Distinct().ToHashSet();
        candidate.CandidateSkills.Clear();
        foreach (var skillId in newSkillIds)
            candidate.CandidateSkills.Add(new CandidateSkill { SkillOptionId = skillId });

        await db.SaveChangesAsync();
        return (await GetByIdAsync(id), null);
    }

    public async Task<StatusHistoryDto?> AddStatusAsync(
        int id, StatusChangeDto dto, string? changedBy = null, int? currentUserId = null)
    {
        var candidate = await db.Candidates.FindAsync(id);
        if (candidate is null) return null;

        var entry = new StatusHistory
        {
            CandidateId = id,
            Status = dto.Status,
            Comment = dto.Comment,
            TaskDetails = dto.TaskDetails?.Trim(),
            SubmissionUrl = dto.SubmissionUrl?.Trim(),
            InterviewAt = dto.InterviewAt,
            ChangedBy = changedBy ?? dto.ChangedBy ?? "Unknown",
        };

        // On completion, link the entry to the interview it concludes. The per-interviewer
        // evaluation summary is surfaced live (structured) via StatusHistoryDto.EvaluationSummaries,
        // rendered as cards on the timeline — not baked into the comment text.
        if (dto.Status == InterviewCompleted)
        {
            var completedInterviewId = await db.Interviews
                .Where(i => i.CandidateId == id)
                .OrderByDescending(i => i.CreatedAt)
                .Select(i => (int?)i.Id)
                .FirstOrDefaultAsync();
            if (completedInterviewId is int cid)
                entry.InterviewId = cid;
        }

        // The move was checked against the status loaded earlier. Making it conditional on that status lets only one of two
        // requests through; the other waits for the first to commit and then matches nothing. Same approach as a draft
        // approval (#268), rather than a concurrency token, which would also fail an unrelated profile edit.
        await using var tx = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync() : null;
        var checkedStatus = candidate.CurrentStatus;
        var claimed = await db.Candidates.Where(c => c.Id == id && c.CurrentStatus == checkedStatus)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.CurrentStatus, dto.Status).SetProperty(c => c.UpdatedAt, DateTime.UtcNow));
        if (claimed == 0) throw new StatusConflictException();

        db.StatusHistories.Add(entry);
        candidate.CurrentStatus = dto.Status;
        candidate.UpdatedAt = DateTime.UtcNow;

        // When scheduling an interview, create the Interview + assigned interviewers in the
        // same save (StatusHistory nav sets the FK). Notifications follow once we have the Id.
        Interview? interview = null;
        var pastBooking = dto.InterviewAt is DateTime bookedAt && bookedAt.ToUniversalTime() <= DateTime.UtcNow;
        if (dto.Status == InterviewScheduled && dto.InterviewAt is not null &&
            dto.InterviewerUserIds is { Count: > 0 })
        {
            interview = new Interview
            {
                CandidateId = id,
                StatusHistory = entry,
                ScheduledAt = dto.InterviewAt.Value,
                DurationMinutes = NormalizeDuration(dto.InterviewDurationMinutes),
                ShareEarlierRoundsWithPanel = dto.ShareEarlierRoundsWithPanel,
                CreatedByUserId = currentUserId,
                Interviewers = dto.InterviewerUserIds
                    .Distinct()
                    .Select(uid => new InterviewInterviewer { UserId = uid })
                    .ToList(),
                Tags = (dto.InterviewTypeOptionIds ?? [])
                    .Distinct()
                    .Select(tid => new InterviewTag { InterviewTypeOptionId = tid })
                    .ToList(),
            };
            // The opening entry in the booking's narrative. Without it a later reschedule has no
            // origin to point back to on the timeline.
            interview.Events.Add(new InterviewEvent
            {
                EventType = InterviewEventTypes.Scheduled,
                NewScheduledAt = interview.ScheduledAt,
                // A booking for a time already past carries its reason (#263).
                Reason = pastBooking ? dto.Comment?.Trim() : null,
                ActorUserId = currentUserId,
                ActorName = entry.ChangedBy,
            });
            db.Interviews.Add(interview);
        }

        await db.SaveChangesAsync();
        if (tx is not null) await tx.CommitAsync(); // People are told only once the change is certain.

        if (interview is not null)
        {
            // The job opening's name, which is what the UI links a candidate to; the legacy free text is
            // empty for them, which left the role line of these emails blank (#188).
            var roleName = (candidate.RoleAppliedOptionId is int roleOptionId
                ? await db.RoleAppliedOptions.Where(o => o.Id == roleOptionId).Select(o => o.Name).FirstOrDefaultAsync()
                : null) ?? candidate.AppliedRole;
            // Earlier rounds shared with the new panel (#187), now that the booking has an id.
            var withEarlierRounds = dto.ShareEarlierRoundsWithPanel
                ? await panelAutoShare.SyncAsync(
                    interview, dto.InterviewerUserIds!.Distinct().ToList(), true, currentUserId)
                : [];
            var interviewUrl = $"{PublicLinks.BaseUrl(config)}/interviews/{interview.Id}";
            var invite = new InterviewInviteDetails(
                interview.Id, candidate.FullName, roleName,
                interview.ScheduledAt, interview.DurationMinutes, interviewUrl);
            var calendar = CalendarInvite.Build(invite);

            foreach (var uid in dto.InterviewerUserIds!.Distinct())
            {
                // The time has already passed (#263): an in-app notice only, no email, Slack or calendar invite.
                if (pastBooking)
                {
                    await notificationService.NotifyAsync(
                        uid, "Interview assigned",
                        $"You have been assigned to the interview with {candidate.FullName}, recorded as held on " +
                        $"{interview.ScheduledAt:dd MMM yyyy, HH:mm} UTC.",
                        $"/interviews/{interview.Id}");
                    continue;
                }

                var interviewer = await db.Users.FindAsync(uid);
                var hasEarlierRounds = withEarlierRounds.Contains(uid);
                var earlierRoundsUrl = hasEarlierRounds
                    ? $"{PublicLinks.BaseUrl(config)}{EvaluationAccess.SharedReportLink(candidate.Id)}"
                    : null;
                var (emailSubject, emailHtml) = EmailTemplates.InterviewAssigned(
                    interviewer?.Name ?? "there", candidate.FullName, roleName,
                    interview.ScheduledAt, interviewUrl, invite, earlierRoundsUrl);

                await notificationService.NotifyAsync(
                    uid, "Interview assigned",
                    $"You have been assigned to interview {candidate.FullName}."
                    + (hasEarlierRounds ? " Earlier rounds' evaluations are available to you." : ""),
                    $"/interviews/{interview.Id}", emailSubject, emailHtml, calendar,
                    category: NotificationCategories.InterviewAssigned);
            }
        }

        var interviewers = interview is null
            ? []
            : await db.Users
                .Where(u => dto.InterviewerUserIds!.Contains(u.Id))
                .OrderBy(u => u.Name)
                .Select(u => new InterviewInterviewerDto(u.Id, u.Name))
                .ToListAsync();

        var interviewTags = interview is null || dto.InterviewTypeOptionIds is not { Count: > 0 }
            ? []
            : await db.InterviewTypeOptions
                .Where(t => dto.InterviewTypeOptionIds.Contains(t.Id))
                .OrderBy(t => t.Name)
                .Select(t => t.Name)
                .ToListAsync();

        return new StatusHistoryDto(
            entry.Id,
            entry.Status,
            entry.Comment,
            entry.TaskDetails,
            entry.SubmissionUrl,
            entry.InterviewAt,
            entry.ChangedAt,
            entry.ChangedBy,
            interview?.Id,
            interviewers,
            interviewTags,
            [],
            interview?.ScheduledAt,
            interview?.Status,
            interview is null ? null : [new InterviewEventDto(
                InterviewEventTypes.Scheduled, null, interview.ScheduledAt, null, entry.ChangedBy, interview.CreatedAt)]);
    }

    private static CandidateDetailDto MapToDetail(Candidate c) => new(
        c.Id, c.FullName, c.Email, c.Phone, c.CurrentTitle,
        c.RelevantExperience,
        c.Skills, c.Summary, c.LinkedInUrl,
        c.GithubUrl, c.PortfolioUrl, c.AppliedRole,
        c.IsReferred, c.ReferenceName, c.ReferenceEmail, c.ReferenceEmployeeId,
        c.RoleAppliedOptionId,
        c.RoleAppliedOption != null ? c.RoleAppliedOption.Name : null,
        c.CandidateSkills
            .Select(cs => new SkillOptionDto(cs.SkillOption.Id, cs.SkillOption.Name, cs.SkillOption.SortOrder, cs.SkillOption.IsActive))
            .OrderBy(s => s.SortOrder).ThenBy(s => s.Name).ToList(),
        c.CurrentStatus, c.CreatedAt, c.UpdatedAt,
        c.CVFiles.Select(f => new CVFileDto(f.Id, f.OriginalFileName, f.FileType, f.FileSizeBytes, f.UploadedAt)).ToList(),
        c.StatusHistories.Select(s => ToStatusHistoryDto(s, c.Interviews)).ToList(),
        c.RoleAppliedOption != null ? c.RoleAppliedOption.EndDate : null,
        c.RoleAppliedOption != null && c.RoleAppliedOption.EndDate < DateTime.UtcNow,
        c.SourceOptionId,
        c.SourceOption != null ? c.SourceOption.Name : null,
        c.SourceDetail,
        c.Location,
        c.LeetCodeUrl,
        c.CodeforcesUrl,
        c.HackerRankUrl,
        c.GitLabUrl,
        c.Educations.Select(ed => new CandidateEducationDto(ed.Id, ed.Degree, ed.Institution, ed.GraduationYear, ed.Cgpa)).ToList(),
        c.Experiences.Select(ex => new CandidateExperienceDto(ex.Id, ex.JobTitle, ex.Company, ex.Duration, ex.Description)).ToList(),
        c.ReferenceSource
    );

    /// <summary>Where a referral being saved came from (#157). Null when the candidate was not referred.</summary>
    internal static async Task<string?> ReferenceSourceAsync(
        EmployeeDirectoryService? directory, bool isReferred, string? employeeId, string? email) =>
        !isReferred ? null
        : directory is not null ? await directory.VerifyAsync(employeeId, email)
        : string.IsNullOrWhiteSpace(employeeId) ? ReferenceSources.Manual : ReferenceSources.DirectoryUnverified;

    /// <summary>
    /// Maps a status-history entry to its DTO, attaching the linked interview id and its
    /// interviewers when the entry created one (the "Interview Scheduled" entry).
    /// </summary>
    private static StatusHistoryDto ToStatusHistoryDto(StatusHistory s, IEnumerable<Interview> interviews)
    {
        // The scheduled entry carries the interview's interviewers + type tags (via StatusHistoryId).
        var scheduled = interviews.FirstOrDefault(i => i.StatusHistoryId == s.Id);
        var interviewers = scheduled?.Interviewers
            .OrderBy(ii => ii.User.Name)
            .Select(ii => new InterviewInterviewerDto(ii.UserId, ii.User.Name))
            .ToList() ?? [];
        var interviewTags = scheduled?.Tags
            .Select(t => t.InterviewTypeOption.Name)
            .OrderBy(n => n)
            .ToList() ?? [];

        // An "Interview Completed" entry links (InterviewId) to the interview it concludes; surface
        // a live, structured per-interviewer evaluation summary for card rendering on the timeline.
        var completed = s.InterviewId is int iid ? interviews.FirstOrDefault(i => i.Id == iid) : null;
        var evaluationSummaries = completed?.Evaluations
            .Where(e => e.IsSubmitted)
            .OrderBy(e => e.InterviewerUser != null ? e.InterviewerUser.Name : "")
            .Select(e => new EvaluationSummaryDto(
                e.InterviewerUser != null ? e.InterviewerUser.Name : "Unknown",
                e.OverallRating,
                e.Recommendation,
                e.RecommendationOther,
                e.SubmittedAt))
            .ToList() ?? [];

        // s.InterviewAt stays the honest record of what was first booked; InterviewScheduledAt is
        // where the booking stands now, which is what the timeline headline should read.
        var events = scheduled?.Events
            .OrderBy(e => e.CreatedAt)
            .Select(e => new InterviewEventDto(
                e.EventType, e.PreviousScheduledAt, e.NewScheduledAt, e.Reason, e.ActorName, e.CreatedAt))
            .ToList();

        return new StatusHistoryDto(
            s.Id,
            s.Status,
            s.Comment,
            s.TaskDetails,
            s.SubmissionUrl,
            s.InterviewAt,
            s.ChangedAt,
            s.ChangedBy,
            scheduled?.Id ?? s.InterviewId,
            interviewers,
            interviewTags,
            evaluationSummaries,
            scheduled?.ScheduledAt,
            scheduled?.Status,
            events is { Count: > 0 } ? events : null);
    }

    /// <summary>Trim to null so a blank source detail isn't persisted as an empty string.</summary>
    private static string? CleanText(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>
    /// Clamped so a bad or missing value can't produce a nonsensical calendar event (a zero-length
    /// or all-day block). Defaults to the standard hour.
    /// </summary>
    private static int NormalizeDuration(int? minutes) =>
        minutes is int m && m > 0 ? Math.Clamp(m, 5, 480) : 60;

    private static bool RequiresComment(string status) =>
        status is Reject or Discontinued or OfferDeclined;

    private static bool HasStatus(Candidate candidate, string status) =>
        candidate.CurrentStatus == status || candidate.StatusHistories.Any(h => h.Status == status);

    private static bool HasAnyStatus(Candidate candidate, string[] statuses) =>
        statuses.Contains(candidate.CurrentStatus) ||
        candidate.StatusHistories.Any(h => statuses.Contains(h.Status));
}
