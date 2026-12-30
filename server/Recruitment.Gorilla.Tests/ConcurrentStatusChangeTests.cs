using System.Net;
using Microsoft.EntityFrameworkCore;
using Recruitment.Gorilla.API.DTOs;
using Recruitment.Gorilla.API.Models;
using Recruitment.Gorilla.API.Services;
using Recruitment.Gorilla.Tests.Infrastructure;

namespace Recruitment.Gorilla.Tests;

/// <summary>Of several status changes at once only one happens, with one interview and one set of notifications (#276).</summary>
[Collection(ApiCollection.Name)]
public class ConcurrentStatusChangeApiTests(ApiFixture fx)
{
    private const int Rounds = 5;

    [Fact]
    public async Task Parallel_bookings_make_one_interview()
    {
        var token = await fx.LoginAsync(fx.AdminEmail);
        for (var round = 0; round < Rounds; round++)
        {
            var id = await fx.NewCandidateAsync(fx.AdminId, fx.RoleId, status: "Call for Interview");
            var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => fx.SendAsync(HttpMethod.Post, $"/api/candidates/{id}/status", token,
                new { status = "Interview Scheduled", interviewAt = DateTime.UtcNow.AddDays(2), interviewerUserIds = new[] { fx.InterviewerId } })));

            Assert.Single(results, r => r.StatusCode == HttpStatusCode.OK);
            // One that arrives after the winner has finished is an ordinary refused move, a 400.
            Assert.All(results.Where(r => r.StatusCode != HttpStatusCode.OK),
                r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.Conflict, HttpStatusCode.BadRequest }));
            Assert.Equal(1, await fx.CountStatusRowsAsync(id, "Interview Scheduled"));
            await fx.WithDbAsync(async db =>
            {
                var interview = await db.Interviews.SingleAsync(i => i.CandidateId == id);
                Assert.Equal(1, await db.Notifications.CountAsync(n => n.UserId == fx.InterviewerId && n.LinkUrl == $"/interviews/{interview.Id}"));
            });
        }
    }

    [Fact]
    public async Task Parallel_cancels_step_the_candidate_back_once()
    {
        var token = await fx.LoginAsync(fx.AdminEmail);
        for (var round = 0; round < Rounds; round++)
        {
            var candidateId = await fx.NewCandidateAsync(fx.AdminId, fx.RoleId, status: "Interview Scheduled");
            var id = await fx.NewInterviewAsync(candidateId, fx.InterviewerId);
            var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ =>
                fx.SendAsync(HttpMethod.Post, $"/api/interviews/{id}/cancel", token, new { reason = "No longer needed" })));

            Assert.Single(results, r => r.StatusCode == HttpStatusCode.OK);
            Assert.Equal(3, results.Count(r => r.StatusCode == HttpStatusCode.Conflict));
            Assert.Equal(1, await fx.CountStatusRowsAsync(candidateId, "Call for Interview"));
            await fx.WithDbAsync(async db => Assert.Equal(1, await db.InterviewEvents.CountAsync(e => e.InterviewId == id)));
        }
    }

    [Fact]
    public async Task Cancelling_while_the_candidate_is_deleted_never_deadlocks()
    {
        var token = await fx.LoginAsync(fx.AdminEmail);
        for (var round = 0; round < 25; round++)
        {
            var candidateId = await fx.NewCandidateAsync(fx.AdminId, fx.RoleId, status: "Interview Scheduled");
            var id = await fx.NewInterviewAsync(candidateId, fx.InterviewerId);

            // A deadlock would be an unhandled exception, which the test host throws from here.
            var cancel = fx.SendAsync(HttpMethod.Post, $"/api/interviews/{id}/cancel", token, new { reason = "Off" });
            var delete = fx.SendAsync(HttpMethod.Delete, $"/api/candidates/{candidateId}", token);
            await Task.WhenAll(cancel, delete);

            Assert.Equal(HttpStatusCode.NoContent, (await delete).StatusCode);
            Assert.Contains((await cancel).StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.NotFound });
        }
    }
}

[Collection(MySqlCollection.Name)]
public class StatusConflictTests(MySqlDatabaseFixture fixture) : DbTestBase(fixture)
{
    [Fact]
    public async Task A_move_checked_against_a_status_that_has_since_changed_is_refused_and_writes_nothing()
    {
        var candidate = new Candidate { FullName = "Ada", Email = $"{Guid.NewGuid():N}@x.co", RelevantExperience = "1 Year", CurrentStatus = "Uploaded" };
        Db.Candidates.Add(candidate);
        await Db.SaveChangesAsync();
        var service = Candidates();
        var next = await Db.StatusTransitions.Where(t => t.IsActive && t.FromStatusOption.Name == "Uploaded" && t.ToStatusOption.IsActive)
            .OrderBy(t => t.Id).Select(t => t.ToStatusOption.Name).FirstAsync();
        var move = new StatusChangeDto(next, "ok", "task", "https://x.co");
        Assert.Null(await service.ValidateStatusChangeAsync(candidate.Id, move));

        // Another request gets in between the check and the change.
        await Db.Candidates.Where(c => c.Id == candidate.Id).ExecuteUpdateAsync(s => s.SetProperty(c => c.CurrentStatus, "Reject"));

        await Assert.ThrowsAsync<StatusConflictException>(() => service.AddStatusAsync(candidate.Id, move));

        Assert.Equal("Reject", await Db.Candidates.AsNoTracking().Where(c => c.Id == candidate.Id).Select(c => c.CurrentStatus).SingleAsync());
        Assert.False(await Db.StatusHistories.AnyAsync(h => h.CandidateId == candidate.Id));
    }
}
