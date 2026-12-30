using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Recruitment.Gorilla.API.Controllers;
using Recruitment.Gorilla.API.Data;
using Recruitment.Gorilla.API.Models;
using Recruitment.Gorilla.API.Services;
using Recruitment.Gorilla.Tests.Infrastructure;

namespace Recruitment.Gorilla.Tests;

/// <summary>An upload that cannot be stored is a readable 400, and never leaves a file without a draft (#273).</summary>
[Collection(ApiCollection.Name)]
public class CVUploadLimitsTests(ApiFixture fx)
{
    private async Task<HttpResponseMessage> UploadAsync(string fileName, byte[] pdf, string batchId, string? batchName = null)
    {
        var form = new MultipartFormDataContent
        {
            { new ByteArrayContent(pdf), "file", fileName },
            { new StringContent(fx.RoleId.ToString()), "roleAppliedOptionId" },
            { new StringContent(batchId), "batchId" },
        };
        if (batchName is not null) form.Add(new StringContent(batchName), "batchName");
        return await fx.SendMultipartAsync("/api/cvupload", await fx.LoginAsync(fx.AdminEmail), form);
    }

    [Theory]
    [InlineData(101, 10, 10, "batch id or batch label is too long")]
    [InlineData(32, 201, 10, "batch id or batch label is too long")]
    [InlineData(32, 10, 256, "file name cannot be longer than 255")]
    public async Task A_name_that_does_not_fit_is_a_400_and_stores_no_file(int batchId, int batchName, int fileName, string reason)
    {
        var before = fx.UploadedFileNames();
        var batch = Guid.NewGuid().ToString("N").PadRight(batchId, 'b');

        var response = await UploadAsync(new string('f', fileName - 4) + ".pdf", ApiFixture.MinimalPdf($"{Guid.NewGuid()}"), batch, new string('n', batchName));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(reason, await response.Content.ReadAsStringAsync());
        Assert.Equal(before, fx.UploadedFileNames());
        Assert.Equal(0, await fx.CandidateDraftCountAsync(batch));
    }

    [Fact]
    public async Task The_longest_names_allowed_upload_and_a_long_title_from_the_file_name_is_cut()
    {
        var response = await UploadAsync($"Ada_Lovelace_{new string('t', 238)}.pdf", ApiFixture.MinimalPdf($"{Guid.NewGuid()}"),
            Guid.NewGuid().ToString("N").PadRight(100, 'b'), new string('n', 200));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var draft = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        fx.DeleteStoredUpload(draft.GetProperty("storedFileName").GetString()!);
        Assert.Equal(new string('t', 200), draft.GetProperty("currentTitle").GetString());
    }
}

[Collection(MySqlCollection.Name)]
public class CVUploadDraftFailureTests(MySqlDatabaseFixture fixture) : DbTestBase(fixture)
{
    private readonly MySqlDatabaseFixture _fixture = fixture;

    [Fact]
    public async Task Parsed_values_that_do_not_fit_are_cut_or_left_out()
    {
        var draft = await CandidateDrafts().CreateDraftAsync(
            "cv.pdf", $"{Guid.NewGuid()}.pdf", "PDF", 1, null, null,
            new string('n', 300), new string('e', 300) + "@x.co", new string('1', 60), "https://x.co/" + new string('l', 500), "https://github.com/ada",
            null, null, location: new string('p', 300));

        var stored = await Db.CandidateDrafts.AsNoTracking().SingleAsync(d => d.Id == draft.Id);
        Assert.Equal((200, 200), (stored.FullName!.Length, stored.Location!.Length));
        Assert.Equal((null, null, null), (stored.Email, stored.Phone, stored.LinkedInUrl));
        Assert.Equal("https://github.com/ada", stored.GithubUrl);
    }

    private sealed class FailingSave : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData e, InterceptionResult<int> r, CancellationToken ct = default) =>
            throw new DbUpdateException("simulated");
    }

    private sealed class Silent : ICVUploadProgressNotifier
    {
        public Task NotifyProgressAsync(string? userId, string? batchId, CVUploadProgressEvent progress) => Task.CompletedTask;
    }

    [Fact]
    public async Task A_draft_that_cannot_be_saved_takes_its_file_with_it()
    {
        // Its own uploads folder, so only this upload can show up in it.
        var env = new TestWebHostEnvironment { ContentRootPath = Directory.CreateTempSubdirectory("rg-upload").FullName };
        var role = new RoleAppliedOption { Name = $"R-{Guid.NewGuid():N}", IsActive = true, EndDate = DateTime.UtcNow.AddDays(1) };
        await using (var setup = _fixture.NewContext()) { setup.Add(role); await setup.SaveChangesAsync(); }
        var connection = TestConnection.ForDatabase(_fixture.DatabaseName);
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseMySql(connection, ServerVersion.AutoDetect(connection)).AddInterceptors(new FailingSave()).Options);
        var user = SignedIn(1, API.Auth.Roles.Admin);
        var drafts = new CandidateDraftService(db, Audit(), user, env, NullLogger<CandidateDraftService>.Instance, Candidates());
        var controller = new CVUploadController(new CVParserService(), drafts, new CvFileIntake(drafts, env), env, new Silent(), user, NullLogger<CVUploadController>.Instance);
        var bytes = ApiFixture.MinimalPdf($"{Guid.NewGuid()}");

        try
        {
            await Assert.ThrowsAsync<DbUpdateException>(() =>
                controller.Upload(new FormFile(new MemoryStream(bytes), 0, bytes.Length, "file", "cv.pdf"), roleAppliedOptionId: role.Id));

            // The folder exists, so the file was written and then removed.
            Assert.Empty(Directory.GetFiles(Path.Combine(env.ContentRootPath, UploadPaths.FolderName)));
        }
        finally { Directory.Delete(env.ContentRootPath, recursive: true); }
    }
}
