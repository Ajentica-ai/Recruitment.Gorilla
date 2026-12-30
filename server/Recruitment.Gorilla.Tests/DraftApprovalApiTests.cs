using System.Net;
using Microsoft.EntityFrameworkCore;
using Recruitment.Gorilla.Tests.Infrastructure;

namespace Recruitment.Gorilla.Tests;

/// <summary>Approving a draft through the real API (#268): once, all or nothing, and only while it is pending.</summary>
[Collection(ApiCollection.Name)]
public class DraftApprovalApiTests(ApiFixture fx)
{
    private static string NewEmail() => $"{Guid.NewGuid():N}@example.com";

    private object Payload(string email) => new
    {
        fullName = "Ada Lovelace", email, relevantExperience = "3 Years", roleAppliedOptionId = fx.RoleId,
    };

    private async Task<HttpResponseMessage> PostAsync(int draftId, string action, object body) =>
        await fx.SendAsync(HttpMethod.Post, $"/api/candidate-drafts/{draftId}/{action}", await fx.LoginAsync(fx.AdminEmail), body);

    [Fact]
    public async Task Approving_twice_creates_one_candidate_and_the_second_is_a_409()
    {
        var (id, stored) = await fx.NewPendingDraftAsync(fx.AdminId);
        var email = NewEmail();
        Assert.Equal(HttpStatusCode.OK, (await PostAsync(id, "approve", Payload(email))).StatusCode);

        var second = await PostAsync(id, "approve", Payload(email));
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Contains("already been approved", await second.Content.ReadAsStringAsync());
        await fx.WithDbAsync(async db =>
        {
            Assert.Equal(1, await db.Candidates.CountAsync(c => c.Email == email));
            Assert.Equal(1, await db.CVFiles.CountAsync(f => f.StoredFileName == stored));
        });
    }

    [Fact]
    public async Task Parallel_approvals_create_one_candidate()
    {
        var token = await fx.LoginAsync(fx.AdminEmail);
        for (var round = 0; round < 5; round++)
        {
            var (id, _) = await fx.NewPendingDraftAsync(fx.AdminId);
            var email = NewEmail();
            var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ =>
                fx.SendAsync(HttpMethod.Post, $"/api/candidate-drafts/{id}/approve", token, Payload(email))));

            Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.OK));
            Assert.Equal(5, results.Count(r => r.StatusCode == HttpStatusCode.Conflict));
            await fx.WithDbAsync(async db => Assert.Equal(1, await db.Candidates.CountAsync(c => c.Email == email)));
        }
    }

    [Fact]
    public async Task A_discarded_draft_cannot_be_approved_or_edited()
    {
        var (id, _) = await fx.NewPendingDraftAsync(fx.AdminId);
        var email = NewEmail();
        Assert.Equal(HttpStatusCode.OK, (await PostAsync(id, "discard", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await PostAsync(id, "approve", Payload(email))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await fx.SendAsync(HttpMethod.Put, $"/api/candidate-drafts/{id}",
            await fx.LoginAsync(fx.AdminEmail), Payload(email))).StatusCode);
        await fx.WithDbAsync(async db =>
        {
            Assert.False(await db.Candidates.AnyAsync(c => c.Email == email));
            Assert.NotEqual(email, (await db.CandidateDrafts.SingleAsync(d => d.Id == id)).Email);
        });
    }

    [Fact]
    public async Task An_approved_draft_cannot_be_discarded_or_edited()
    {
        var (id, _) = await fx.NewPendingDraftAsync(fx.AdminId);
        await PostAsync(id, "approve", Payload(NewEmail()));
        Assert.Equal(HttpStatusCode.Conflict, (await PostAsync(id, "discard", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await fx.SendAsync(HttpMethod.Put, $"/api/candidate-drafts/{id}",
            await fx.LoginAsync(fx.AdminEmail), Payload(NewEmail()))).StatusCode);
        await fx.WithDbAsync(async db => Assert.Equal("Approved", (await db.CandidateDrafts.SingleAsync(d => d.Id == id)).Status));
    }

    [Fact]
    public async Task A_cv_that_is_already_on_a_candidate_is_refused()
    {
        var (id, stored) = await fx.NewPendingDraftAsync(fx.AdminId);
        var other = await fx.NewCandidateWithCvAsync(fx.AdminId, "text");
        await fx.WithDbAsync(db => db.CVFiles.Where(f => f.CandidateId == other).ExecuteUpdateAsync(s => s.SetProperty(f => f.StoredFileName, stored)));

        var email = NewEmail();
        Assert.Equal(HttpStatusCode.Conflict, (await PostAsync(id, "approve", Payload(email))).StatusCode);
        await fx.WithDbAsync(async db =>
        {
            Assert.False(await db.Candidates.AnyAsync(c => c.Email == email));
            Assert.Equal("Pending", (await db.CandidateDrafts.SingleAsync(d => d.Id == id)).Status); // the claim was undone
        });
    }

    [Fact]
    public async Task When_the_second_half_fails_nothing_is_left_behind()
    {
        // A file name longer than its column on CVFiles cannot come from the app. It makes the rows written after the
        // candidate fail, which is the case that used to leave a candidate without a CV or a history.
        var (id, _) = await fx.NewPendingDraftAsync(fx.AdminId);
        await fx.WithDbAsync(db => db.CandidateDrafts.Where(d => d.Id == id).ExecuteUpdateAsync(s => s.SetProperty(d => d.FileType, "far-too-long-type")));

        var email = NewEmail();
        await Assert.ThrowsAsync<DbUpdateException>(() => PostAsync(id, "approve", Payload(email))); // a 500 outside the test host
        await fx.WithDbAsync(async db =>
        {
            Assert.False(await db.Candidates.AnyAsync(c => c.Email == email));
            Assert.Equal("Pending", (await db.CandidateDrafts.SingleAsync(d => d.Id == id)).Status);
        });
    }

    [Fact]
    public async Task Deleting_one_of_two_candidates_that_share_a_cv_keeps_the_file_for_the_other()
    {
        // Pairs like this exist from before approvals were limited to one.
        var stored = $"{Guid.NewGuid()}.pdf";
        var path = fx.WriteStoredUpload(stored, "%PDF-1.4 shared"u8.ToArray());
        try
        {
            var ids = new List<int> { await fx.NewCandidateWithCvAsync(fx.AdminId, "a"), await fx.NewCandidateWithCvAsync(fx.AdminId, "b") };
            await fx.WithDbAsync(db => db.CVFiles.Where(f => ids.Contains(f.CandidateId)).ExecuteUpdateAsync(s => s.SetProperty(f => f.StoredFileName, stored)));
            var token = await fx.LoginAsync(fx.AdminEmail);

            Assert.Equal(HttpStatusCode.NoContent, (await fx.SendAsync(HttpMethod.Delete, $"/api/candidates/{ids[0]}", token)).StatusCode);
            Assert.True(File.Exists(path));
            Assert.Equal(HttpStatusCode.NoContent, (await fx.SendAsync(HttpMethod.Delete, $"/api/candidates/{ids[1]}", token)).StatusCode);
            Assert.False(File.Exists(path));
        }
        finally
        {
            fx.DeleteStoredUpload(stored);
        }
    }
}
