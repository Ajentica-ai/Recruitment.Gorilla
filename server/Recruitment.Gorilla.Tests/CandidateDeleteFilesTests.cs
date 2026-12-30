using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Recruitment.Gorilla.API.Data;
using Recruitment.Gorilla.API.Models;
using Recruitment.Gorilla.API.Services;
using Recruitment.Gorilla.Tests.Infrastructure;

namespace Recruitment.Gorilla.Tests;

/// <summary>Deleting a candidate removes the CV and source draft that are only theirs, after the rows are gone (#275).</summary>
[Collection(MySqlCollection.Name)]
public class CandidateDeleteFilesTests(MySqlDatabaseFixture fixture) : DbTestBase(fixture)
{
    private readonly MySqlDatabaseFixture _fixture = fixture;

    private readonly TestWebHostEnvironment _env = new() { ContentRootPath = Directory.CreateTempSubdirectory("rg-delete").FullName };

    private CandidateService Service(AppDbContext? db = null) => new(db ?? Db, _env, Notifications(), TestConfig(), PanelAutoShare());

    private string NewFile()
    {
        var name = $"{Guid.NewGuid()}.pdf";
        Directory.CreateDirectory(Path.Combine(_env.ContentRootPath, UploadPaths.FolderName));
        File.WriteAllText(PathOf(name), "cv");
        return name;
    }

    private string PathOf(string name) => Path.Combine(_env.ContentRootPath, UploadPaths.FolderName, name);

    private static async Task<int> AddCandidateAsync(AppDbContext db, string file)
    {
        var candidate = new Candidate
        {
            FullName = "Ada", Email = $"{Guid.NewGuid():N}@x.co", RelevantExperience = "1 Year",
            CVFiles = [new CVFile { OriginalFileName = "cv.pdf", StoredFileName = file, FileType = "PDF" }],
        };
        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();
        return candidate.Id;
    }

    private async Task<int> AddDraftAsync(string file, string status)
    {
        var draft = new CandidateDraft { FullName = "Ada", OriginalFileName = "cv.pdf", StoredFileName = file, Status = status };
        Db.CandidateDrafts.Add(draft);
        await Db.SaveChangesAsync();
        return draft.Id;
    }

    private Task<bool> DraftExistsAsync(int id) => Db.CandidateDrafts.AsNoTracking().AnyAsync(d => d.Id == id);

    [Fact]
    public async Task The_approved_draft_and_the_file_go_with_the_candidate()
    {
        var file = NewFile();
        var draft = await AddDraftAsync(file, "Approved");

        Assert.True(await Service().DeleteAsync(await AddCandidateAsync(Db, file)));

        Assert.False(await DraftExistsAsync(draft));
        Assert.False(File.Exists(PathOf(file)));
    }

    [Theory]
    [InlineData("Pending")]
    [InlineData("Discarded")]
    public async Task A_draft_that_was_not_approved_keeps_itself_and_the_file(string status)
    {
        var file = NewFile();
        var draft = await AddDraftAsync(file, status);

        Assert.True(await Service().DeleteAsync(await AddCandidateAsync(Db, file)));

        Assert.True(await DraftExistsAsync(draft));
        Assert.True(File.Exists(PathOf(file)));
    }

    [Fact]
    public async Task Two_candidates_sharing_a_cv_lose_the_file_and_the_draft_only_with_the_last_one()
    {
        var file = NewFile();
        var draft = await AddDraftAsync(file, "Approved");
        var first = await AddCandidateAsync(Db, file);
        var second = await AddCandidateAsync(Db, file);

        await Service().DeleteAsync(first);
        Assert.True(await DraftExistsAsync(draft));
        Assert.True(File.Exists(PathOf(file)));

        await Service().DeleteAsync(second);
        Assert.False(await DraftExistsAsync(draft));
        Assert.False(File.Exists(PathOf(file)));
    }

    private sealed class FailingSave : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData e, InterceptionResult<int> r, CancellationToken ct = default) =>
            throw new DbUpdateException("simulated");
    }

    [Fact]
    public async Task A_delete_that_fails_leaves_the_file()
    {
        var file = NewFile();
        int id;
        await using (var setup = _fixture.NewContext()) id = await AddCandidateAsync(setup, file);
        var connection = TestConnection.ForDatabase(_fixture.DatabaseName);
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseMySql(connection, ServerVersion.AutoDetect(connection)).AddInterceptors(new FailingSave()).Options);

        await Assert.ThrowsAsync<DbUpdateException>(() => Service(db).DeleteAsync(id));

        Assert.True(File.Exists(PathOf(file)));
        await using var check = _fixture.NewContext();
        await check.Candidates.Where(c => c.Id == id).ExecuteDeleteAsync();
    }
}
