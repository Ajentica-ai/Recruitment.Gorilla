using System.Net;
using Microsoft.EntityFrameworkCore;
using Recruitment.Gorilla.API.Models;
using Recruitment.Gorilla.Tests.Infrastructure;

namespace Recruitment.Gorilla.Tests;

/// <summary>Draft edits and discards, a cancel that moves the candidate, and CV access all leave an audit row (#279).</summary>
[Collection(ApiCollection.Name)]
public class AuditTrailGapsTests(ApiFixture fx)
{
    private async Task<HttpResponseMessage> AsAdminAsync(HttpMethod method, string url, object? body = null)
    {
        var token = await fx.LoginAsync(fx.AdminEmail);
        return body is null ? await fx.SendAsync(method, url, token) : await fx.SendAsync(method, url, token, body);
    }

    private async Task<AuditLog> RowAsync(string action, string entityType, int entityId)
    {
        var row = await fx.AuditRowAsync(action, entityId);
        Assert.NotNull(row);
        Assert.Equal((entityType, (int?)fx.AdminId), (row.EntityType, row.ActorUserId));
        return row;
    }

    [Fact]
    public async Task Editing_a_draft_records_which_fields_changed_but_not_their_values()
    {
        var (id, _) = await fx.NewPendingDraftAsync(fx.AdminId);
        var body = new { fullName = "Ada Lovelace", email = "ada@example.com" };

        Assert.Equal(HttpStatusCode.OK, (await AsAdminAsync(HttpMethod.Put, $"/api/candidate-drafts/{id}", body)).StatusCode);

        var row = await RowAsync("CandidateDraft.Updated", "CandidateDraft", id);
        Assert.Equal("Changed: Email, FullName", row.Details);

        // Saving again with nothing changed is not an edit. The discard after it is queued later, so once that has landed the save would have too.
        Assert.Equal(HttpStatusCode.OK, (await AsAdminAsync(HttpMethod.Put, $"/api/candidate-drafts/{id}", body)).StatusCode);
        await AsAdminAsync(HttpMethod.Post, $"/api/candidate-drafts/{id}/discard");
        await RowAsync("CandidateDraft.Discarded", "CandidateDraft", id);
        await fx.WithDbAsync(async db => Assert.Equal(1, await db.AuditLogs.CountAsync(a => a.Action == "CandidateDraft.Updated" && a.EntityId == id)));
    }

    [Fact]
    public async Task A_bulk_discard_records_each_draft()
    {
        var first = (await fx.NewPendingDraftAsync(fx.AdminId)).Id;
        var second = (await fx.NewPendingDraftAsync(fx.AdminId)).Id;

        await AsAdminAsync(HttpMethod.Post, "/api/candidate-drafts/bulk-discard", new { draftIds = new[] { first, second } });

        await RowAsync("CandidateDraft.Discarded", "CandidateDraft", first);
        await RowAsync("CandidateDraft.Discarded", "CandidateDraft", second);
    }

    [Fact]
    public async Task Cancelling_records_the_status_change_only_when_the_candidate_moves()
    {
        var moved = await fx.NewCandidateAsync(fx.AdminId, fx.RoleId, status: "Interview Scheduled");
        var rejected = await fx.NewCandidateAsync(fx.AdminId, fx.RoleId, status: "Reject");
        foreach (var candidate in new[] { rejected, moved })
        {
            var interview = await fx.NewInterviewAsync(candidate, fx.InterviewerId);
            Assert.Equal(HttpStatusCode.OK, (await AsAdminAsync(HttpMethod.Post, $"/api/interviews/{interview}/cancel", new { reason = "Off" })).StatusCode);
        }

        Assert.Contains("Call for Interview", (await RowAsync("Candidate.StatusChanged", "Candidate", moved)).Summary);
        await fx.WithDbAsync(async db => Assert.False(await db.AuditLogs.AnyAsync(a => a.Action == "Candidate.StatusChanged" && a.EntityId == rejected)));
    }

    [Fact]
    public async Task Opening_and_downloading_a_cv_are_recorded_apart_and_a_refused_request_is_not()
    {
        var candidate = await fx.NewCandidateWithCvAsync(fx.AdminId, "text");
        var file = await fx.CvFileIdAsync(candidate);
        var stored = "";
        await fx.WithDbAsync(async db => stored = (await db.CVFiles.SingleAsync(f => f.Id == file)).StoredFileName);
        fx.WriteStoredUpload(stored, "%PDF-1.4"u8.ToArray());
        try
        {
            var refused = await fx.SendAsync(HttpMethod.Get, $"/api/candidates/{candidate}/cv/{file}", await fx.LoginAsync(fx.InterviewerEmail));
            Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);

            Assert.Equal(HttpStatusCode.OK, (await AsAdminAsync(HttpMethod.Get, $"/api/candidates/{candidate}/cv/{file}?preview=true")).StatusCode);
            await RowAsync("Candidate.CvPreviewed", "Candidate", candidate);
            await fx.WithDbAsync(async db => Assert.Equal(1, await db.AuditLogs.CountAsync(a => a.EntityId == candidate && a.Action.StartsWith("Candidate.Cv"))));

            Assert.Equal(HttpStatusCode.OK, (await AsAdminAsync(HttpMethod.Get, $"/api/candidates/{candidate}/cv/{file}")).StatusCode);
            await RowAsync("Candidate.CvDownloaded", "Candidate", candidate);
        }
        finally { fx.DeleteStoredUpload(stored); }
    }

    [Fact]
    public async Task Someone_reading_a_cv_through_a_share_is_recorded_too()
    {
        var candidate = await fx.NewCandidateWithCvAsync(fx.AdminId, "text");
        var file = await fx.CvFileIdAsync(candidate);
        var stored = "";
        await fx.WithDbAsync(async db =>
        {
            stored = (await db.CVFiles.SingleAsync(f => f.Id == file)).StoredFileName;
            db.EvaluationAccessGrants.Add(new EvaluationAccessGrant { CandidateId = candidate, GranteeUserId = fx.InterviewerId, GrantedByUserId = fx.AdminId });
            await db.SaveChangesAsync();
        });
        fx.WriteStoredUpload(stored, "%PDF-1.4"u8.ToArray());
        try
        {
            var response = await fx.SendAsync(HttpMethod.Get, $"/api/shared-evaluations/candidates/{candidate}/cv/{file}", await fx.LoginAsync(fx.InterviewerEmail));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var row = await fx.AuditRowAsync("Candidate.CvDownloaded", candidate);
            Assert.Equal(fx.InterviewerId, row?.ActorUserId);
            Assert.EndsWith("through a share", row!.Summary);
        }
        finally { fx.DeleteStoredUpload(stored); }
    }
}
