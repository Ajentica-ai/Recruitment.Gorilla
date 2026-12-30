using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Recruitment.Gorilla.API.Auth;
using Recruitment.Gorilla.API.DTOs;
using Recruitment.Gorilla.API.Models;
using Recruitment.Gorilla.API.Services;

namespace Recruitment.Gorilla.API.Controllers;

[ApiController]
[Authorize(Roles = Roles.CanWriteCandidate)]
[Route("api/cvupload")]
public class CVUploadController(
    CVParserService parser,
    CandidateDraftService draftService,
    CvFileIntake intake,
    IWebHostEnvironment env,
    ICVUploadProgressNotifier progressNotifier,
    CurrentUser currentUser,
    ILogger<CVUploadController> logger) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Upload(
        IFormFile file,
        [FromForm] string? batchId = null,
        [FromForm] string? batchName = null,
        [FromForm] int? fileIndex = null,
        [FromForm] int? totalFiles = null,
        [FromForm] int? roleAppliedOptionId = null,
        [FromForm] string? ocrText = null)
    {
        var bId = batchId ?? Guid.NewGuid().ToString("N");
        var idx = fileIndex ?? 0;
        var total = totalFiles ?? 1;

        var invalid = CvFileIntake.ValidateBatch(bId, batchName) ?? CvFileIntake.Validate(file);
        if (invalid is not null)
        {
            logger.LogWarning("Rejected file {FileIndex} of batch {BatchId}: {Reason}", idx, bId, invalid);
            await progressNotifier.NotifyProgressAsync(currentUser.UserId?.ToString(), new CVUploadProgressEvent(
                bId, idx, total, file?.FileName ?? "unknown", "error", 0, invalid));
            return BadRequest(invalid);
        }

        if (await draftService.ValidateJobOpeningForCallerAsync(roleAppliedOptionId, required: true) is string roleError)
        {
            logger.LogWarning("Rejected file {FileIndex} of batch {BatchId}: {Reason}", idx, bId, roleError);
            await progressNotifier.NotifyProgressAsync(currentUser.UserId?.ToString(), new CVUploadProgressEvent(
                bId, idx, total, file.FileName, "error", 0, roleError));
            return BadRequest(roleError);
        }

        var (fileHash, duplicateError) = await intake.CheckDuplicateAsync(file);
        if (duplicateError is not null)
        {
            logger.LogWarning("Rejected file {FileIndex} of batch {BatchId}: duplicate of an already uploaded CV.", idx, bId);
            await progressNotifier.NotifyProgressAsync(currentUser.UserId?.ToString(), new CVUploadProgressEvent(
                bId, idx, total, file.FileName, "error", 0, duplicateError));
            return Conflict(duplicateError);
        }

        // Notify client parsing has started
        await progressNotifier.NotifyProgressAsync(currentUser.UserId?.ToString(), new CVUploadProgressEvent(
            bId, idx, total, file.FileName, "parsing", 30, null));

        var stored = await intake.SaveAsync(file, fileHash);
        var (storedName, fileType) = (stored.StoredFileName, stored.FileType);
        var fullPath = UploadPaths.Resolve(env.ContentRootPath, storedName)!;

        ParsedCVResult parsed;
        bool readFromScan;
        string rawText;
        try
        {
            (parsed, readFromScan, rawText) = parser.ParseDetailed(fullPath, fileType, UsableOcrText(ocrText, bId, idx));
        }
        catch (Exception ex)
        {
            // The signature check only confirms the file starts like a PDF or a zip; the content itself can still be
            // damaged or (for a PDF) encrypted, which the parser discovers only once it tries to open it. Whatever it
            // throws (PdfPig and the Open XML packaging layer use their own, unrelated exception types) is the same
            // problem to the caller: this file cannot be read. Nothing has been persisted yet, so only the file
            // already written to disk needs cleaning up (#236).
            intake.Delete(storedName);
            var unreadableMessage = fileType == "PDF"
                ? "This PDF could not be read. It may be damaged or password-protected."
                : "This Word document could not be read. It may be damaged or password-protected.";
            logger.LogWarning(ex, "Rejected file {FileIndex} of batch {BatchId}: could not be parsed as {FileType}.", idx, bId, fileType);
            await progressNotifier.NotifyProgressAsync(currentUser.UserId?.ToString(), new CVUploadProgressEvent(
                bId, idx, total, file.FileName, "error", 0, unreadableMessage));
            return BadRequest(unreadableMessage);
        }
        var name = parsed.Name;

        var (fallbackName, fallbackTitle) = CVParserService.ParseNameAndTitleFromFileName(file.FileName);
        if (string.IsNullOrWhiteSpace(name)) name = fallbackName;

        // Persist draft to MySQL database for long-term review
        CandidateDraft draftEntity;
        try
        {
            draftEntity = await draftService.CreateDraftAsync(
                file.FileName, storedName, fileType, file.Length,
                bId, batchName, name, parsed.Email, parsed.Phone, parsed.LinkedIn, parsed.Github, parsed.Skills, parsed.Summary,
                parsed.Location, parsed.LeetCode, parsed.Codeforces, parsed.HackerRank, parsed.GitLab,
                parsed.Educations, parsed.Experiences,
                roleAppliedOptionId: roleAppliedOptionId,
                fileHash: fileHash,
                relevantExperience: CVParserService.EstimateRelevantExperience(parsed.Experiences, DateTime.UtcNow),
                readFromScan: readFromScan,
                rawText: rawText,
                currentTitle: fallbackTitle);
        }
        catch
        {
            // Without a draft nothing points at the file, so nothing would ever remove it (#273).
            intake.Delete(storedName);
            throw;
        }

        var eduDtos = parsed.Educations.Select((e, i) => new CandidateEducationDto(i + 1, e.Degree, e.Institution, e.GraduationYear, e.Cgpa)).ToList();
        var expDtos = parsed.Experiences.Select((e, i) => new CandidateExperienceDto(i + 1, e.JobTitle, e.Company, e.Duration, e.Description)).ToList();

        // What was stored, which may be shorter than what was parsed.
        var draft = new CVDraftDto(
            draftEntity.FullName, draftEntity.Email, draftEntity.Phone, draftEntity.CurrentTitle, parsed.Skills, parsed.Summary,
            draftEntity.LinkedInUrl, draftEntity.GithubUrl,
            file.FileName, storedName, fileType, file.Length,
            draftEntity.Id, bId, batchName,
            draftEntity.Location, draftEntity.LeetCodeUrl, draftEntity.CodeforcesUrl, draftEntity.HackerRankUrl, draftEntity.GitLabUrl,
            eduDtos, expDtos, readFromScan);

        logger.LogInformation(
            "Parsed & persisted a CV ({FileType}, {Size} bytes) as Draft #{DraftId} stored as {StoredName}.",
            fileType, file.Length, draftEntity.Id, storedName);

        // Broadcast successful extraction via SignalR
        await progressNotifier.NotifyProgressAsync(currentUser.UserId?.ToString(), new CVUploadProgressEvent(
            bId, idx, total, file.FileName, "completed", 100, null));

        return Ok(draft);
    }

    /// <summary>The browser's OCR text is a hint for scanned files, so it is capped; anything larger is ignored, not rejected.</summary>
    internal const int MaxOcrTextChars = 200_000;

    private string? UsableOcrText(string? ocrText, string batchId, int fileIndex)
    {
        if (string.IsNullOrWhiteSpace(ocrText)) return null;
        if (ocrText.Length <= MaxOcrTextChars) return ocrText;
        logger.LogWarning("Ignored OCR text for file {FileIndex} of batch {BatchId}: {Length} characters is over the {Max} limit.", fileIndex, batchId, ocrText.Length, MaxOcrTextChars);
        return null;
    }
}
