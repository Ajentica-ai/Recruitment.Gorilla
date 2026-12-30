using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Recruitment.Gorilla.API.Models;
using Recruitment.Gorilla.API.Services;
using Recruitment.Gorilla.Tests.Infrastructure;

namespace Recruitment.Gorilla.Tests;

/// <summary>CVs stored before their text was kept are read once (#14).</summary>
public class CvTextBackfillTests : DbTestBase
{
    private readonly string _root = Directory.CreateTempSubdirectory("rg-backfill-").FullName;

    public CvTextBackfillTests(MySqlDatabaseFixture fixture) : base(fixture) =>
        Directory.CreateDirectory(Path.Combine(_root, UploadPaths.FolderName));

    private CvTextBackfillService Service() => new(
        Db, new CVParserService(), new TestWebHostEnvironment { ContentRootPath = _root }, NullLogger<CvTextBackfillService>.Instance);

    private string Store(byte[]? content)
    {
        var name = $"{Guid.NewGuid()}.pdf";
        if (content is not null) File.WriteAllBytes(Path.Combine(_root, UploadPaths.FolderName, name), content);
        return name;
    }

    private int AddCv(byte[]? content, string? rawText = null)
    {
        var file = new CVFile
        {
            CandidateId = Data.AddCandidate().Id, OriginalFileName = "cv.pdf", StoredFileName = Store(content), FileType = "PDF", RawText = rawText,
        };
        Db.CVFiles.Add(file);
        Db.SaveChanges();
        return file.Id;
    }

    private Task<string?> TextOf(int id) => Db.CVFiles.AsNoTracking().Where(f => f.Id == id).Select(f => f.RawText).SingleAsync();

    [Fact]
    public async Task Reads_only_what_was_never_read_and_leaves_missing_files_for_later()
    {
        var old = AddCv(ApiFixture.MinimalPdf("Legacy Kubernetes engineer"));
        var damaged = AddCv("%PDF-1.4 not really"u8.ToArray());
        var missing = AddCv(null);
        var done = AddCv(ApiFixture.MinimalPdf("on disk"), rawText: "already read");
        var draft = new CandidateDraft { OriginalFileName = "d.pdf", StoredFileName = Store(ApiFixture.MinimalPdf("Pending Terraform draft")) };
        Db.CandidateDrafts.Add(draft);
        Db.SaveChanges();

        await Service().RunAsync();

        Assert.Contains("Legacy Kubernetes engineer", await TextOf(old));
        Assert.Equal("", await TextOf(damaged));
        Assert.Null(await TextOf(missing));
        Assert.Equal("already read", await TextOf(done));
        Assert.Contains("Pending Terraform draft",
            await Db.CandidateDrafts.AsNoTracking().Where(d => d.Id == draft.Id).Select(d => d.RawText).SingleAsync());

        Assert.Equal(0, await Service().RunAsync());
        Directory.Delete(_root, recursive: true);
    }
}
