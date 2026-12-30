using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Recruitment.Gorilla.API.Data;
using Recruitment.Gorilla.API.Models;
using Recruitment.Gorilla.API.Services;
using Recruitment.Gorilla.API.Services.Background;
using Recruitment.Gorilla.Tests.Infrastructure;

namespace Recruitment.Gorilla.Tests;

/// <summary>An audit entry that does not fit is shortened, and one the database refuses costs only itself (#272).</summary>
[Collection(MySqlCollection.Name)]
public class AuditLossTests(MySqlDatabaseFixture fixture) : DbTestBase(fixture)
{
    private readonly MySqlDatabaseFixture _fixture = fixture;

    /// <summary>Runs the real worker over the queue and returns what was stored. These rows are committed, so each test uses its own entity type.</summary>
    private async Task<List<AuditLog>> FlushAsync(AuditLogQueue queue, string entityType)
    {
        var services = new ServiceCollection().AddScoped(_ => _fixture.NewContext()).BuildServiceProvider();
        var worker = new AuditLogBatchWorker(queue, services.GetRequiredService<IServiceScopeFactory>(), NullLogger<AuditLogBatchWorker>.Instance);
        await worker.StartAsync(CancellationToken.None);
        await Task.Delay(200);
        await worker.StopAsync(CancellationToken.None); // waits for the final flush

        await using var db = _fixture.NewContext();
        return await db.AuditLogs.Where(a => a.EntityType == entityType).OrderBy(a => a.EntityId).ToListAsync();
    }

    private static string NewType() => Guid.NewGuid().ToString("N");

    [Fact]
    public async Task An_oversized_entry_is_shortened_and_the_rest_of_the_batch_is_kept()
    {
        var queue = new AuditLogQueue();
        var type = NewType();
        var audit = new AuditService(Db, new CurrentUser(new Microsoft.AspNetCore.Http.HttpContextAccessor()), NullLogger<AuditService>.Instance, queue);
        await audit.RecordAsync("Fits", 1, "Ada", type, 1, "short", "short");
        await audit.RecordAsync(new string('a', 100), 1, new string('n', 300), type, 2, new string('s', 500), new string('d', 1200));

        var rows = await FlushAsync(queue, type);

        Assert.Equal([1, 2], rows.Select(r => r.EntityId));
        Assert.Equal("short", rows[0].Details);
        Assert.Equal(new string('d', 999) + "\u2026", rows[1].Details);
        Assert.Equal((80, 200, 400), (rows[1].Action.Length, rows[1].ActorName.Length, rows[1].Summary!.Length));
    }

    [Fact]
    public async Task Shortening_never_cuts_an_emoji_in_half()
    {
        var type = NewType();
        await Audit().RecordAsync("Emoji", 1, "Ada", type, 1, details: new string('d', 998) + "\U0001F600\U0001F600");

        Assert.Equal(new string('d', 998) + "\u2026", (await Db.AuditLogs.SingleAsync(a => a.EntityType == type)).Details);
    }

    [Fact]
    public async Task A_row_the_database_refuses_does_not_take_the_others_with_it()
    {
        var queue = new AuditLogQueue();
        var type = NewType();
        for (var i = 1; i <= 5; i++)
            await queue.QueueAsync(new AuditLog
            {
                Timestamp = DateTime.UtcNow, ActorName = "Ada", Action = "Bulk", EntityType = type, EntityId = i,
                Details = i == 3 ? new string('x', 1200) : "ok",
            });

        Assert.Equal([1, 2, 4, 5], (await FlushAsync(queue, type)).Select(r => r.EntityId));
    }
}

[Collection(ApiCollection.Name)]
public class AuditLongReasonApiTests(ApiFixture fx)
{
    [Fact]
    public async Task Cancelling_with_the_longest_reason_allowed_is_still_audited()
    {
        var candidateId = await fx.NewCandidateAsync(fx.AdminId, fx.RoleId, status: "Interview Scheduled");
        var id = await fx.NewInterviewAsync(candidateId, fx.InterviewerId);

        var response = await fx.SendAsync(HttpMethod.Post, $"/api/interviews/{id}/cancel", await fx.LoginAsync(fx.AdminEmail), new { reason = new string('r', 1000) });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var row = await fx.AuditRowAsync("Interview.Cancelled", id);
        Assert.NotNull(row);
        Assert.EndsWith("\u2026", row.Details);
    }
}
