using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Recruitment.Gorilla.API.Auth;
using Recruitment.Gorilla.API.Data;
using Recruitment.Gorilla.API.DTOs;
using Recruitment.Gorilla.API.Models;

namespace Recruitment.Gorilla.API.Services;

public class CandidateDraftService(
    AppDbContext db,
    AuditService audit,
    CurrentUser currentUser,
    IWebHostEnvironment env,
    ILogger<CandidateDraftService> logger,
    CandidateService candidates,
    EmployeeDirectoryService? directory = null)
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true
    };

    /// <summary>SHA-256 of a file's content as uppercase hex (64 chars).</summary>
    public static string ComputeFileHash(Stream content) => Convert.ToHexString(SHA256.HashData(content));

    /// <summary>
    /// Returns why a CV with this content can't be uploaded again, or null when it is new. A CV counts as
    /// a duplicate while it sits in a Pending draft or is attached to a candidate; Discarded drafts and
    /// deleted candidates free it up. Rows stored before hashing existed have no hash, so same-size ones
    /// are hashed from disk here and the hash is saved for next time.
    /// </summary>
    public async Task<string?> FindDuplicateUploadAsync(string fileHash, long fileSizeBytes)
    {
        if (await db.CandidateDrafts.AnyAsync(d => d.Status == "Pending" && d.FileHash == fileHash))
            return PendingDuplicateMessage;
        if (await db.CVFiles.AnyAsync(f => f.FileHash == fileHash))
            return CandidateDuplicateMessage;

        var legacyDrafts = await db.CandidateDrafts
            .Where(d => d.Status == "Pending" && d.FileHash == null && d.FileSizeBytes == fileSizeBytes)
            .ToListAsync();
        var legacyFiles = await db.CVFiles
            .Where(f => f.FileHash == null && f.FileSizeBytes == fileSizeBytes)
            .ToListAsync();
        if (legacyDrafts.Count == 0 && legacyFiles.Count == 0) return null;

        foreach (var d in legacyDrafts) d.FileHash = HashStoredFile(d.StoredFileName);
        foreach (var f in legacyFiles) f.FileHash = HashStoredFile(f.StoredFileName);
        await db.SaveChangesAsync();

        if (legacyDrafts.Any(d => d.FileHash == fileHash)) return PendingDuplicateMessage;
        if (legacyFiles.Any(f => f.FileHash == fileHash)) return CandidateDuplicateMessage;
        return null;
    }

    private const string PendingDuplicateMessage =
        "This CV has already been uploaded and is waiting for review in Drafts.";
    private const string CandidateDuplicateMessage =
        "This CV has already been uploaded for an existing candidate.";

    /// <summary>
    /// Checks a job opening (a <see cref="RoleAppliedOption"/>) is one the caller may use right now:
    /// it must exist, be active, and not be past its end date. A Recruiter is further restricted to
    /// openings they are assigned to; Admin and Super Admin may use any open opening.
    /// Returns an error message, or null when the opening is fine to use.
    /// </summary>
    public async Task<string?> ValidateJobOpeningForCallerAsync(int? roleId, bool required)
    {
        if (roleId is not int id)
            return required ? "Select a job opening." : null;

        var role = await db.RoleAppliedOptions
            .Include(r => r.Recruiters)
            .FirstOrDefaultAsync(r => r.Id == id);

        if (role is null || !role.IsActive || role.EndDate < DateTime.UtcNow)
            return "The selected job opening is not open.";

        if (!currentUser.IsInAnyRole(Roles.SuperAdmin, Roles.Admin) &&
            !role.Recruiters.Any(rr => rr.UserId == currentUser.UserId))
            return "You are not assigned to this job opening.";

        return null;
    }

    private string? HashStoredFile(string storedFileName)
    {
        var path = UploadPaths.Resolve(env.ContentRootPath, storedFileName);
        if (path is null || !File.Exists(path)) return null;
        using var stream = File.OpenRead(path);
        return ComputeFileHash(stream);
    }

    /// <summary>
    /// Restricts a draft query to the drafts the caller may see or act on: every draft for Admin and
    /// Super Admin; for a Recruiter, the ones they uploaded themselves plus any draft for a job opening
    /// they are assigned to as a recruiter (matching <see cref="CandidateService"/>'s candidate scoping).
    ///
    /// Every read and write goes through this, not only the list. The list was scoped while the by-id
    /// read, update, approve, discard and their bulk forms loaded drafts by id alone, so a Recruiter who
    /// knew or guessed an id could read another user's parsed CV, or approve it and become the owner of
    /// the candidate it produced.
    ///
    /// It fails closed. The old list check applied its filter only when the caller had a user id, so a
    /// non-privileged caller without one fell through to every draft. Now that caller sees none.
    /// </summary>
    private IQueryable<CandidateDraft> ScopedDrafts()
    {
        if (currentUser.IsInAnyRole(Roles.SuperAdmin, Roles.Admin)) return db.CandidateDrafts;
        if (currentUser.UserId is not int uid) return db.CandidateDrafts.Where(_ => false);
        return db.CandidateDrafts.Where(d => d.UploadedByUserId == uid ||
            (d.RoleAppliedOption != null && d.RoleAppliedOption.Recruiters.Any(rr => rr.UserId == uid)));
    }

    public async Task<PagedDraftsResultDto> GetDraftsAsync(DraftsFilterQuery query)
    {
        var baseQuery = ScopedDrafts();

        // Aggregate counts across statuses
        var totalPending = await baseQuery.CountAsync(d => d.Status == "Pending");
        var totalApproved = await baseQuery.CountAsync(d => d.Status == "Approved");
        var totalDiscarded = await baseQuery.CountAsync(d => d.Status == "Discarded");

        // Filter by Status
        if (!string.IsNullOrWhiteSpace(query.Status) && query.Status != "all")
        {
            baseQuery = baseQuery.Where(d => d.Status == query.Status);
        }

        // Filter by Batch
        if (!string.IsNullOrWhiteSpace(query.BatchId))
        {
            baseQuery = baseQuery.Where(d => d.BatchId == query.BatchId);
        }

        // Filter by Role
        if (query.RoleId.HasValue)
        {
            baseQuery = baseQuery.Where(d => d.RoleAppliedOptionId == query.RoleId.Value);
        }

        // Search text (Name, Email, Skills, Filename, Location)
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim().ToLower();
            baseQuery = baseQuery.Where(d =>
                (d.FullName != null && d.FullName.ToLower().Contains(search)) ||
                (d.Email != null && d.Email.ToLower().Contains(search)) ||
                (d.Skills != null && d.Skills.ToLower().Contains(search)) ||
                (d.Location != null && d.Location.ToLower().Contains(search)) ||
                d.OriginalFileName.ToLower().Contains(search));
        }

        var totalCount = await baseQuery.CountAsync();

        // Apply Cursor filter for pagination (assuming ordered by Id DESC)
        if (query.Cursor.HasValue)
        {
            baseQuery = baseQuery.Where(d => d.Id < query.Cursor.Value);
        }

        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);
        var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);

        var items = await baseQuery
            .OrderByDescending(d => d.Id)
            .Skip(query.Cursor.HasValue ? 0 : (page - 1) * pageSize)
            .Take(pageSize)
            .Include(d => d.RoleAppliedOption)
            .Select(d => new CandidateDraftListItemDto(
                d.Id,
                d.FullName,
                d.Email,
                d.Phone,
                d.CurrentTitle,
                d.RelevantExperience,
                d.Skills,
                d.RoleAppliedOptionId,
                d.RoleAppliedOption != null ? d.RoleAppliedOption.Name : null,
                d.OriginalFileName,
                d.StoredFileName,
                d.FileType,
                d.FileSizeBytes,
                d.Status,
                d.BatchId,
                d.BatchName,
                d.CreatedAt,
                d.Location
            ))
            .ToListAsync();

        int? nextCursor = items.Count == pageSize ? items.Last().Id : null;

        return new PagedDraftsResultDto(
            items,
            totalCount,
            page,
            pageSize,
            totalPages,
            totalPending,
            totalApproved,
            totalDiscarded,
            nextCursor
        );
    }

    public async Task<CandidateDraftDto?> GetDraftByIdAsync(int id)
    {
        var d = await ScopedDrafts()
            .Include(d => d.RoleAppliedOption)
            .Include(d => d.SourceOption)
            .Include(d => d.UploadedByUser)
            .FirstOrDefaultAsync(d => d.Id == id);

        if (d == null) return null;

        List<CandidateEducationDto>? educations = null;
        if (!string.IsNullOrWhiteSpace(d.EducationJson))
        {
            try { educations = JsonSerializer.Deserialize<List<CandidateEducationDto>>(d.EducationJson, JsonOpts); } catch { }
        }

        List<CandidateExperienceDto>? experiences = null;
        if (!string.IsNullOrWhiteSpace(d.ExperienceJson))
        {
            try { experiences = JsonSerializer.Deserialize<List<CandidateExperienceDto>>(d.ExperienceJson, JsonOpts); } catch { }
        }

        return new CandidateDraftDto(
            d.Id,
            d.FullName,
            d.Email,
            d.Phone,
            d.CurrentTitle,
            d.RelevantExperience,
            d.Skills,
            d.Summary,
            d.LinkedInUrl,
            d.GithubUrl,
            d.PortfolioUrl,
            d.RoleAppliedOptionId,
            d.RoleAppliedOption?.Name,
            d.SourceOptionId,
            d.SourceOption?.Name,
            d.SourceDetail,
            d.OriginalFileName,
            d.StoredFileName,
            d.FileType,
            d.FileSizeBytes,
            d.Status,
            d.BatchId,
            d.BatchName,
            d.UploadedByUserId,
            d.UploadedByUser?.Name,
            d.CreatedAt,
            d.UpdatedAt,
            d.Location,
            d.LeetCodeUrl,
            d.CodeforcesUrl,
            d.HackerRankUrl,
            d.GitLabUrl,
            educations,
            experiences,
            d.ReadFromScan
        );
    }

    /// <summary>Re-estimates the Relevant Experience preset from the roles on screen, so the review form can refresh it as roles are edited.</summary>
    public string? EstimateRelevantExperience(List<EstimateExperienceItemDto>? experiences) =>
        CVParserService.EstimateRelevantExperience(
            (experiences ?? []).Select(e => new ParsedExperience("", "", e.Duration, null, e.StartMonth, e.EndMonth)),
            DateTime.UtcNow);

    public async Task<List<DraftBatchSummaryDto>> GetBatchesAsync()
    {
        var query = ScopedDrafts();

        var flat = await query
            .Where(d => d.BatchId != null)
            .Select(d => new { d.BatchId, d.BatchName, d.Status, d.CreatedAt })
            .ToListAsync();

        var batches = flat
            .GroupBy(d => new { d.BatchId, d.BatchName })
            .Select(g => new DraftBatchSummaryDto(
                g.Key.BatchId!,
                g.Key.BatchName ?? g.Key.BatchId!,
                g.Count(),
                g.Count(d => d.Status == "Pending"),
                g.Count(d => d.Status == "Approved"),
                g.Count(d => d.Status == "Discarded"),
                g.Min(d => d.CreatedAt)
            ))
            .OrderByDescending(b => b.CreatedAt)
            .ToList();

        return batches;
    }

    public async Task<CandidateDraft> CreateDraftAsync(
        string originalFileName,
        string storedFileName,
        string fileType,
        long fileSizeBytes,
        string? batchId,
        string? batchName,
        string? fullName,
        string? email,
        string? phone,
        string? linkedIn,
        string? github,
        string? skills,
        string? summary,
        string? location = null,
        string? leetCode = null,
        string? codeforces = null,
        string? hackerRank = null,
        string? gitLab = null,
        List<ParsedEducation>? educations = null,
        List<ParsedExperience>? experiences = null,
        int? roleAppliedOptionId = null,
        string? fileHash = null,
        string? relevantExperience = null,
        bool readFromScan = false,
        string? rawText = null,
        string? currentTitle = null)
    {
        // The parser can take a whole paragraph for a name or a title. A cut one is still a useful hint for the reviewer;
        // a cut email address or link is a wrong one, so those are left out instead (#273).
        static string? Cut(string? value, int max) => value?.Length > max ? value[..(char.IsHighSurrogate(value[max - 1]) ? max - 1 : max)] : value;
        static string? OrNone(string? value, int max) => value?.Length > max ? null : value;

        var eduDtos = educations?.Select((e, idx) => new CandidateEducationDto(idx + 1, e.Degree, e.Institution, e.GraduationYear, e.Cgpa)).ToList();
        var expDtos = experiences?.Select((e, idx) => new CandidateExperienceDto(idx + 1, e.JobTitle, e.Company, e.Duration, e.Description, e.StartMonth, e.EndMonth)).ToList();

        var draft = new CandidateDraft
        {
            OriginalFileName = originalFileName,
            StoredFileName = storedFileName,
            FileType = fileType,
            FileSizeBytes = fileSizeBytes,
            FileHash = fileHash,
            ReadFromScan = readFromScan,
            RawText = rawText,
            BatchId = batchId,
            BatchName = batchName,
            FullName = Cut(fullName, 200),
            Email = OrNone(email, CandidateFieldLimits.Email),
            Phone = OrNone(phone, CandidateFieldLimits.Phone),
            CurrentTitle = Cut(currentTitle, CandidateFieldLimits.CurrentTitle),
            LinkedInUrl = OrNone(linkedIn, CandidateFieldLimits.Url),
            GithubUrl = OrNone(github, CandidateFieldLimits.Url),
            Skills = skills,
            Summary = summary,
            RelevantExperience = Cut(relevantExperience, CandidateFieldLimits.RelevantExperience),
            Location = Cut(location, CandidateFieldLimits.Location),
            LeetCodeUrl = OrNone(leetCode, CandidateFieldLimits.Url),
            CodeforcesUrl = OrNone(codeforces, CandidateFieldLimits.Url),
            HackerRankUrl = OrNone(hackerRank, CandidateFieldLimits.Url),
            GitLabUrl = OrNone(gitLab, CandidateFieldLimits.Url),
            EducationJson = eduDtos is { Count: > 0 } ? JsonSerializer.Serialize(eduDtos) : null,
            ExperienceJson = expDtos is { Count: > 0 } ? JsonSerializer.Serialize(expDtos) : null,
            RoleAppliedOptionId = roleAppliedOptionId,
        };

        return await AddDraftAsync(draft);
    }

    /// <summary>Saves a new draft as Pending, owned by the caller.</summary>
    public async Task<CandidateDraft> AddDraftAsync(CandidateDraft draft)
    {
        draft.Status = "Pending";
        draft.UploadedByUserId = currentUser.UserId;
        draft.CreatedAt = DateTime.UtcNow;
        draft.UpdatedAt = DateTime.UtcNow;

        db.CandidateDrafts.Add(draft);
        await db.SaveChangesAsync();

        logger.LogInformation(
            "Created CandidateDraft {DraftId} for file '{OriginalFileName}' in batch '{BatchId}'.",
            draft.Id, draft.OriginalFileName, draft.BatchId);

        return draft;
    }

    // ----- Only a pending draft can change (#268) -----

    /// <summary>What an attempt to change a draft came to. <c>Conflict</c>: it is no longer pending, so nothing was done.</summary>
    public record DraftUpdateResult(CandidateDraftDto? Draft, string? Error, bool Conflict = false)
    {
        public void Deconstruct(out CandidateDraftDto? draft, out string? error) => (draft, error) = (Draft, Error);
    }

    /// <inheritdoc cref="DraftUpdateResult"/>
    /// <param name="Duplicate">Set when a candidate with this email exists and duplicates were not allowed (#269).</param>
    public record ApproveResult(Candidate? Candidate, string? Error, bool Conflict = false, DuplicateCandidateDto? Duplicate = null)
    {
        public void Deconstruct(out Candidate? candidate, out string? error) => (candidate, error) = (Candidate, Error);
    }

    public enum DiscardDraftResult { Discarded, NotFound, NotPending }

    private const string AlreadyApproved = "This draft has already been approved.";
    private const string AlreadyDiscarded = "This draft has been discarded.";

    private static string? NotPendingError(string status) =>
        status == "Pending" ? null : status == "Discarded" ? AlreadyDiscarded : AlreadyApproved;

    /// <summary>
    /// Moves a pending draft to <paramref name="status"/> in one statement, and says whether this call was the one that did.
    /// The database decides, not the status read earlier: of two requests at once, the second waits for the first's
    /// transaction and then finds nothing pending.
    /// </summary>
    private async Task<bool> ClaimPendingAsync(int id, string status)
    {
        var now = DateTime.UtcNow;
        return await db.CandidateDrafts.Where(d => d.Id == id && d.Status == "Pending")
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.Status, status).SetProperty(d => d.UpdatedAt, now)) == 1;
    }

    /// <summary>Starts a transaction unless one is already open (a test wraps each case in one).</summary>
    private async Task<IDbContextTransaction?> BeginIfNoneAsync() =>
        db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync() : null;

    /// <summary>Which error a draft that slipped away between reading and claiming gets.</summary>
    private async Task<string> CurrentStatusErrorAsync(int id) =>
        NotPendingError(await db.CandidateDrafts.Where(d => d.Id == id).Select(d => d.Status).FirstOrDefaultAsync() ?? "Discarded")
        ?? AlreadyApproved;

    public async Task<DraftUpdateResult> UpdateDraftAsync(int id, UpdateCandidateDraftDto dto)
    {
        var draft = await ScopedDrafts().FirstOrDefaultAsync(d => d.Id == id);
        if (draft == null) return new(null, null);
        if (NotPendingError(draft.Status) is string notPending) return new(null, notPending, Conflict: true);

        if (dto.RoleAppliedOptionId != draft.RoleAppliedOptionId &&
            await ValidateJobOpeningForCallerAsync(dto.RoleAppliedOptionId, required: false) is string roleError)
            return new(null, roleError);

        // Only what cannot be stored. A draft may be saved half finished; approval checks the rest.
        if ((CandidateFieldLimits.FirstTooLong(("Full name", dto.FullName, 200))
             ?? CandidateFieldLimits.CheckProfile(dto.Email, dto.Phone, dto.CurrentTitle, dto.RelevantExperience, dto.Location, dto.SourceDetail,
                 dto.LinkedInUrl, dto.GithubUrl, dto.GitLabUrl, dto.PortfolioUrl, dto.LeetCodeUrl, dto.CodeforcesUrl, dto.HackerRankUrl)) is string tooLong)
            return new(null, tooLong);

        // Holds the row until the edit is saved, so it cannot land on a draft approved in the meantime.
        await using var tx = await BeginIfNoneAsync();
        if (!await ClaimPendingAsync(id, "Pending")) return new(null, await CurrentStatusErrorAsync(id), Conflict: true);

        draft.FullName = dto.FullName?.Trim();
        draft.Email = dto.Email?.Trim();
        draft.Phone = dto.Phone?.Trim();
        draft.CurrentTitle = dto.CurrentTitle?.Trim();
        draft.RelevantExperience = dto.RelevantExperience?.Trim();
        draft.Skills = dto.Skills?.Trim();
        draft.Summary = dto.Summary?.Trim();
        draft.LinkedInUrl = dto.LinkedInUrl?.Trim();
        draft.GithubUrl = dto.GithubUrl?.Trim();
        draft.PortfolioUrl = dto.PortfolioUrl?.Trim();
        draft.RoleAppliedOptionId = dto.RoleAppliedOptionId;
        draft.SourceOptionId = dto.SourceOptionId;
        draft.SourceDetail = dto.SourceDetail?.Trim();
        draft.Location = dto.Location?.Trim();
        draft.LeetCodeUrl = dto.LeetCodeUrl?.Trim();
        draft.CodeforcesUrl = dto.CodeforcesUrl?.Trim();
        draft.HackerRankUrl = dto.HackerRankUrl?.Trim();
        draft.GitLabUrl = dto.GitLabUrl?.Trim();

        if (dto.Educations != null)
        {
            draft.EducationJson = dto.Educations.Count > 0 ? JsonSerializer.Serialize(dto.Educations) : null;
        }

        if (dto.Experiences != null)
        {
            draft.ExperienceJson = dto.Experiences.Count > 0 ? JsonSerializer.Serialize(dto.Experiences) : null;
        }

        // Which fields, not their values: the log is kept for good, the draft is not (#279).
        var changed = db.Entry(draft).Properties.Where(p => p.IsModified).Select(p => p.Metadata.Name).Order().ToList();
        draft.UpdatedAt = DateTime.UtcNow;

        await db.SaveChangesAsync();
        if (tx is not null) await tx.CommitAsync();

        if (changed.Count > 0)
            await audit.RecordAsync("CandidateDraft.Updated", nameof(CandidateDraft), id, $"Edited draft #{id}", $"Changed: {string.Join(", ", changed)}");

        return new(await GetDraftByIdAsync(id), null);
    }

    /// <summary>
    /// Creates the candidate a pending draft describes. Everything is one transaction: the draft becomes Approved together
    /// with its candidate, CV, history and skills, or nothing happens. A second approval is a conflict (#268).
    /// </summary>
    public async Task<ApproveResult> ApproveDraftAsync(int id, ApproveCandidateDraftDto dto)
    {
        var draft = await ScopedDrafts().FirstOrDefaultAsync(d => d.Id == id);
        if (draft == null) return new(null, "Draft not found.");
        if (NotPendingError(draft.Status) is string notPending) return new(null, notPending, Conflict: true);

        var fullName = (dto.FullName ?? draft.FullName)?.Trim();
        var email = (dto.Email ?? draft.Email)?.Trim();
        var roleId = dto.RoleAppliedOptionId ?? draft.RoleAppliedOptionId;
        var experience = (dto.RelevantExperience ?? draft.RelevantExperience)?.Trim();

        if (string.IsNullOrWhiteSpace(experience)) experience = "0 Years";

        if (await ValidateJobOpeningForCallerAsync(roleId, required: true) is string roleError)
            return new(null, roleError);

        // What will be stored is what gets checked: the reviewer's value, or the draft's where none was sent.
        var eduList = dto.Educations ?? ReadList<CandidateEducationDto>(draft.EducationJson);
        var expList = dto.Experiences ?? ReadList<CandidateExperienceDto>(draft.ExperienceJson);
        var sourceId = dto.SourceOptionId ?? draft.SourceOptionId;

        // The same rules as creating a candidate (#269).
        var invalid =
            await candidates.ValidateCandidateAsync(fullName ?? "", email ?? "", roleId, dto.SkillOptionIds, experience, sourceId)
            ?? CandidateService.ValidateReference(dto.IsReferred, dto.ReferenceName?.Trim(), dto.ReferenceEmail?.Trim())
            ?? CandidateFieldLimits.CheckProfile(
                email, dto.Phone ?? draft.Phone, dto.CurrentTitle ?? draft.CurrentTitle, experience,
                dto.Location ?? draft.Location, dto.SourceDetail ?? draft.SourceDetail,
                dto.LinkedInUrl ?? draft.LinkedInUrl, dto.GithubUrl ?? draft.GithubUrl, dto.GitLabUrl ?? draft.GitLabUrl,
                dto.PortfolioUrl ?? draft.PortfolioUrl, dto.LeetCodeUrl ?? draft.LeetCodeUrl,
                dto.CodeforcesUrl ?? draft.CodeforcesUrl, dto.HackerRankUrl ?? draft.HackerRankUrl)
            ?? CandidateFieldLimits.CheckReferrer(dto.IsReferred, dto.ReferenceEmail, dto.ReferenceEmployeeId)
            ?? CandidateFieldLimits.CheckRows(eduList, expList);
        if (invalid is not null) return new(null, invalid);

        if (!dto.AllowDuplicate)
        {
            // Named only to someone who may open that candidate, like the create form.
            var scope = currentUser.IsInAnyRole(Roles.SuperAdmin, Roles.Admin) ? (int?)null : currentUser.UserId ?? 0;
            var (existing, exists) = await candidates.FindDuplicateAsync(email!, scope);
            if (exists)
            {
                var message = $"A candidate with email '{email}' already exists.";
                return new(null, message, Conflict: true, new DuplicateCandidateDto(message, existing));
            }
        }

        // Asked before the transaction: it may call the employee directory, and nothing should wait on that (#157).
        var referenceSource = await CandidateService.ReferenceSourceAsync(directory, dto.IsReferred, dto.ReferenceEmployeeId, dto.ReferenceEmail);

        await using var tx = await BeginIfNoneAsync();
        if (!await ClaimPendingAsync(id, "Approved"))
            return new(null, await CurrentStatusErrorAsync(id), Conflict: true);
        // Two candidates must never share a stored file: deleting one would take the other's CV.
        if (await db.CVFiles.AnyAsync(f => f.StoredFileName == draft.StoredFileName))
        {
            if (tx is not null) await tx.RollbackAsync();
            return new(null, "This CV is already attached to a candidate.", Conflict: true);
        }

        var candidate = new Candidate
        {
            FullName = fullName!,
            Email = email!,
            Phone = (dto.Phone ?? draft.Phone)?.Trim(),
            CurrentTitle = (dto.CurrentTitle ?? draft.CurrentTitle)?.Trim(),
            RelevantExperience = experience,
            Skills = (dto.Skills ?? draft.Skills)?.Trim(),
            Summary = (dto.Summary ?? draft.Summary)?.Trim(),
            LinkedInUrl = (dto.LinkedInUrl ?? draft.LinkedInUrl)?.Trim(),
            GithubUrl = (dto.GithubUrl ?? draft.GithubUrl)?.Trim(),
            PortfolioUrl = (dto.PortfolioUrl ?? draft.PortfolioUrl)?.Trim(),
            Location = (dto.Location ?? draft.Location)?.Trim(),
            LeetCodeUrl = (dto.LeetCodeUrl ?? draft.LeetCodeUrl)?.Trim(),
            CodeforcesUrl = (dto.CodeforcesUrl ?? draft.CodeforcesUrl)?.Trim(),
            HackerRankUrl = (dto.HackerRankUrl ?? draft.HackerRankUrl)?.Trim(),
            GitLabUrl = (dto.GitLabUrl ?? draft.GitLabUrl)?.Trim(),
            RoleAppliedOptionId = roleId,
            SourceOptionId = sourceId,
            SourceDetail = (dto.SourceDetail ?? draft.SourceDetail)?.Trim(),
            IsReferred = dto.IsReferred,
            ReferenceName = dto.IsReferred ? dto.ReferenceName?.Trim() : null,
            ReferenceEmail = dto.IsReferred ? dto.ReferenceEmail?.Trim() : null,
            ReferenceEmployeeId = dto.IsReferred ? dto.ReferenceEmployeeId?.Trim() : null,
            ReferenceSource = referenceSource,
            CurrentStatus = "Uploaded",
            BatchId = draft.BatchId,
            BatchName = draft.BatchName,
            OwnerUserId = currentUser.UserId ?? draft.UploadedByUserId,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        // Attach Educations
        if (eduList is { Count: > 0 })
        {
            foreach (var ed in eduList)
            {
                candidate.Educations.Add(new CandidateEducation
                {
                    Degree = ed.Degree,
                    Institution = ed.Institution,
                    GraduationYear = ed.GraduationYear,
                    Cgpa = ed.Cgpa
                });
            }
        }

        // Attach Experiences
        if (expList is { Count: > 0 })
        {
            foreach (var ex in expList)
            {
                candidate.Experiences.Add(new CandidateExperience
                {
                    JobTitle = ex.JobTitle,
                    Company = ex.Company,
                    Duration = ex.Duration,
                    Description = ex.Description
                });
            }
        }

        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();

        // Attach CVFile
        var cvFile = new CVFile
        {
            CandidateId = candidate.Id,
            StoredFileName = draft.StoredFileName,
            OriginalFileName = draft.OriginalFileName,
            FileType = draft.FileType,
            FileSizeBytes = draft.FileSizeBytes,
            FileHash = draft.FileHash,
            RawText = draft.RawText,
            UploadedAt = DateTime.UtcNow
        };
        db.CVFiles.Add(cvFile);

        // Initial status history
        var history = new StatusHistory
        {
            CandidateId = candidate.Id,
            Status = "Uploaded",
            ChangedBy = currentUser.Name ?? "Super Admin",
            ChangedAt = DateTime.UtcNow,
            Comment = $"Imported from draft batch '{draft.BatchName ?? draft.BatchId ?? "Intake"}'"
        };
        db.StatusHistories.Add(history);

        // Link skill options if provided
        if (dto.SkillOptionIds is { Count: > 0 })
        {
            var validSkillIds = await db.SkillOptions
                .Where(s => dto.SkillOptionIds.Contains(s.Id) && s.IsActive)
                .Select(s => s.Id)
                .ToListAsync();

            foreach (var sId in validSkillIds)
            {
                db.CandidateSkills.Add(new CandidateSkill
                {
                    CandidateId = candidate.Id,
                    SkillOptionId = sId
                });
            }
        }

        // The claim above already changed the row; this brings the loaded copy in line with it.
        draft.Status = "Approved";
        draft.RawText = null; // The candidate's CV holds it now; one copy is enough.
        draft.UpdatedAt = DateTime.UtcNow;

        await db.SaveChangesAsync();
        if (tx is not null) await tx.CommitAsync();

        await audit.RecordAsync(
            action: "Candidate.CreatedFromDraft",
            entityType: nameof(Candidate),
            entityId: candidate.Id,
            summary: $"Created candidate {candidate.Id} ('{candidate.FullName}') from draft {draft.Id}.");

        return new(candidate, null);
    }

    /// <summary>A list stored as JSON on the draft, or null when there is none or it cannot be read.</summary>
    private static List<T>? ReadList<T>(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<List<T>>(json, JsonOpts); }
        catch (JsonException) { return null; }
    }

    /// <summary>
    /// Approves each draft on its own, so one that cannot be approved never holds back the rest. The ones left out are
    /// reported with the reason; a duplicate email is one, because nobody has looked at it yet (#269).
    /// </summary>
    public async Task<BulkApproveResultDto> BulkApproveAsync(BulkApproveDraftsDto dto)
    {
        var approved = new List<int>();
        var skipped = new List<SkippedDraftDto>();

        var requested = dto.DraftIds.Distinct().ToList();
        var drafts = await ScopedDrafts().Where(d => requested.Contains(d.Id)).ToDictionaryAsync(d => d.Id);

        foreach (var id in requested)
        {
            // The same answer whether it does not exist or belongs to someone else.
            if (!drafts.TryGetValue(id, out var draft))
            {
                skipped.Add(new SkippedDraftDto(id, null, "This draft is not available."));
                continue;
            }

            // The draft's own values are used for everything not sent here.
            var result = await ApproveDraftAsync(id, new ApproveCandidateDraftDto(
                null, null, null, null, draft.RelevantExperience ?? dto.DefaultRelevantExperience, null, null, null, null, null,
                draft.RoleAppliedOptionId ?? dto.DefaultRoleAppliedOptionId, draft.SourceOptionId ?? dto.DefaultSourceOptionId, null));

            if (result.Candidate is not null) approved.Add(result.Candidate.Id);
            else skipped.Add(new SkippedDraftDto(id, draft.FullName ?? draft.OriginalFileName, result.Error!));
        }

        return new BulkApproveResultDto(approved.Count, approved, skipped);
    }

    /// <summary>Discards a pending draft. One that was approved or discarded already is left as it is (#268).</summary>
    public async Task<DiscardDraftResult> DiscardDraftAsync(int id)
    {
        var draft = await ScopedDrafts().FirstOrDefaultAsync(d => d.Id == id);
        if (draft == null) return DiscardDraftResult.NotFound;
        if (!await ClaimPendingAsync(id, "Discarded")) return DiscardDraftResult.NotPending;
        await db.Entry(draft).ReloadAsync();

        logger.LogInformation("Discarded CandidateDraft {DraftId}.", id);
        await RecordDiscardedAsync(id);
        return DiscardDraftResult.Discarded;
    }

    private Task RecordDiscardedAsync(int id) =>
        audit.RecordAsync("CandidateDraft.Discarded", nameof(CandidateDraft), id, $"Discarded draft #{id}");

    /// <summary>Outcome of deleting a single draft.</summary>
    public enum DeleteDraftResult { Deleted, NotFound, NotDiscarded }

    /// <summary>
    /// Permanently deletes a Discarded draft in the caller's scope, along with its stored CV file when
    /// nothing else uses it. Pending and Approved drafts are refused.
    /// </summary>
    public async Task<DeleteDraftResult> DeleteDraftAsync(int id)
    {
        var draft = await ScopedDrafts().FirstOrDefaultAsync(d => d.Id == id);
        if (draft == null) return DeleteDraftResult.NotFound;
        if (draft.Status != "Discarded") return DeleteDraftResult.NotDiscarded;

        await RemoveDraftsAsync([draft]);
        return DeleteDraftResult.Deleted;
    }

    /// <summary>Permanently deletes the Discarded drafts among <paramref name="draftIds"/> that the caller can see.</summary>
    public async Task<int> BulkDeleteAsync(List<int> draftIds)
    {
        var drafts = await ScopedDrafts()
            .Where(d => draftIds.Contains(d.Id) && d.Status == "Discarded")
            .ToListAsync();
        if (drafts.Count == 0) return 0;

        await RemoveDraftsAsync(drafts);
        return drafts.Count;
    }

    private async Task RemoveDraftsAsync(List<CandidateDraft> drafts)
    {
        var deletedIds = drafts.Select(d => d.Id).ToList();
        var storedNames = drafts.Select(d => d.StoredFileName).Where(n => !string.IsNullOrEmpty(n)).Distinct().ToList();

        db.CandidateDrafts.RemoveRange(drafts);
        await db.SaveChangesAsync();

        // A stored file is shared between a draft and the candidate approved from it, so only remove
        // files that no candidate CV and no remaining draft still points at.
        foreach (var name in storedNames)
        {
            var stillUsed = await db.CVFiles.AnyAsync(f => f.StoredFileName == name)
                || await db.CandidateDrafts.AnyAsync(d => d.StoredFileName == name);
            if (stillUsed) continue;

            var path = UploadPaths.Resolve(env.ContentRootPath, name);
            try
            {
                if (path is not null && File.Exists(path)) File.Delete(path);
            }
            catch (IOException ex)
            {
                logger.LogWarning(ex, "Could not remove CV file {File} of a deleted draft.", name);
            }
        }

        logger.LogInformation("Deleted {Count} discarded CandidateDraft(s): {Ids}.", deletedIds.Count, string.Join(",", deletedIds));
        await audit.RecordAsync(
            action: "CandidateDraft.Deleted",
            entityType: nameof(CandidateDraft),
            entityId: deletedIds.Count == 1 ? deletedIds[0] : null,
            summary: $"Permanently deleted {deletedIds.Count} discarded draft(s): {string.Join(", ", deletedIds.Select(i => "#" + i))}.");
    }

    public async Task<int> BulkDiscardAsync(List<int> draftIds)
    {
        var ids = await ScopedDrafts()
            .Where(d => draftIds.Contains(d.Id) && d.Status == "Pending")
            .Select(d => d.Id)
            .ToListAsync();

        var discarded = 0;
        foreach (var id in ids)
        {
            if (!await ClaimPendingAsync(id, "Discarded")) continue;
            discarded++;
            await RecordDiscardedAsync(id); // One row each, so a draft's history can be found by its id.
        }
        return discarded;
    }
}
