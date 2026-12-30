using Microsoft.EntityFrameworkCore;
using Recruitment.Gorilla.API.Data;

namespace Recruitment.Gorilla.API.Services;

/// <summary>
/// Reads the text of CVs stored before the text was kept (#14), so they become searchable. A null <c>RawText</c> means
/// "not read yet"; a file that was read but has no text, or cannot be opened, is saved as an empty string and never
/// tried again. A file missing from disk stays null, so it is picked up on a later start if the uploads folder returns.
/// </summary>
public class CvTextBackfillService(
    AppDbContext db, CVParserService parser, IWebHostEnvironment env, ILogger<CvTextBackfillService> logger)
{
    private const int BatchSize = 50;

    /// <summary>Fills every row that needs it and returns how many were read.</summary>
    public async Task<int> RunAsync(CancellationToken ct = default)
    {
        var read = 0;

        for (var lastId = 0; ;)
        {
            var batch = await db.CVFiles
                .Where(f => f.RawText == null && f.Id > lastId)
                .OrderBy(f => f.Id).Take(BatchSize)
                .Select(f => new { f.Id, f.StoredFileName, f.FileType })
                .ToListAsync(ct);
            if (batch.Count == 0) break;
            foreach (var file in batch)
            {
                ct.ThrowIfCancellationRequested();
                lastId = file.Id;
                if (ReadText(file.StoredFileName, file.FileType) is not string text) continue;
                read += await db.CVFiles.Where(f => f.Id == file.Id && f.RawText == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(f => f.RawText, text), ct);
            }
        }

        // Drafts still waiting for review hand their text to the candidate when they are approved.
        for (var lastId = 0; ;)
        {
            var batch = await db.CandidateDrafts
                .Where(d => d.RawText == null && d.Status == "Pending" && d.Id > lastId)
                .OrderBy(d => d.Id).Take(BatchSize)
                .Select(d => new { d.Id, d.StoredFileName, d.FileType })
                .ToListAsync(ct);
            if (batch.Count == 0) break;
            foreach (var draft in batch)
            {
                ct.ThrowIfCancellationRequested();
                lastId = draft.Id;
                if (ReadText(draft.StoredFileName, draft.FileType) is not string text) continue;
                read += await db.CandidateDrafts.Where(d => d.Id == draft.Id && d.RawText == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(d => d.RawText, text), ct);
            }
        }

        return read;
    }

    private string? ReadText(string storedFileName, string fileType)
    {
        var path = UploadPaths.Resolve(env.ContentRootPath, storedFileName);
        if (path is null || !File.Exists(path))
        {
            logger.LogWarning("CV file {File} is missing, so its text could not be indexed.", storedFileName);
            return null;
        }
        return parser.ReadTextOrEmpty(path, fileType);
    }
}
