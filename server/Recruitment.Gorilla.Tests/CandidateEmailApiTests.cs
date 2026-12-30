using System.Net;
using System.Text.Json;
using Recruitment.Gorilla.API.Services;
using Recruitment.Gorilla.Tests.Infrastructure;

namespace Recruitment.Gorilla.Tests;

/// <summary>
/// Candidate emails (#15) through the real API: who may see and send them, and when an email is and is not queued.
/// The test host has no mail server, so nothing leaves the machine.
/// </summary>
[Collection(ApiCollection.Name)]
public class CandidateEmailApiTests(ApiFixture fx) : IAsyncLifetime
{
    private string _admin = "";

    public async Task InitializeAsync() => _admin = await fx.LoginAsync(fx.AdminEmail);

    /// <summary>Templates are shared by every test in the run, so each one leaves them off.</summary>
    public async Task DisposeAsync()
    {
        foreach (var template in CandidateEmailTemplates.All) await SwitchAsync(template.Key, on: false);
    }

    private async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {text}");
        return JsonDocument.Parse(text).RootElement.Clone();
    }

    private async Task SwitchAsync(string key, bool on)
    {
        var all = await JsonAsync(await fx.SendAsync(HttpMethod.Get, "/api/config/candidate-emails", _admin));
        var t = all.GetProperty("templates").EnumerateArray().Single(x => x.GetProperty("key").GetString() == key);
        await JsonAsync(await fx.SendAsync(HttpMethod.Put, $"/api/config/candidate-emails/{key}", _admin,
            new { subject = t.GetProperty("subject").GetString(), body = t.GetProperty("body").GetString(), enabled = on }));
    }

    private async Task<List<JsonElement>> LogAsync(int candidateId) =>
        (await JsonAsync(await fx.SendAsync(HttpMethod.Get, $"/api/candidates/{candidateId}/emails", _admin))).EnumerateArray().ToList();

    private Task<HttpResponseMessage> AddStatusAsync(int id, object body) =>
        fx.SendAsync(HttpMethod.Post, $"/api/candidates/{id}/status", _admin, body);

    private static string? Str(JsonElement e, string name) => e.GetProperty(name).GetString();

    /// <summary>Books an interview two days ahead and returns its id.</summary>
    private async Task<int> BookAsync(int candidateId, bool email) =>
        (await JsonAsync(await AddStatusAsync(candidateId, new
        {
            status = "Interview Scheduled", interviewAt = DateTime.UtcNow.AddDays(2), interviewerUserIds = new[] { fx.InterviewerId },
            interviewDurationMinutes = 45, emailCandidate = email,
        }))).GetProperty("interviewId").GetInt32();

    private Task<HttpResponseMessage> RescheduleAsync(int interviewId, DateTime at, int minutes = 45) =>
        fx.SendAsync(HttpMethod.Put, $"/api/interviews/{interviewId}", _admin,
            new { scheduledAt = at, durationMinutes = minutes, interviewerUserIds = new[] { fx.InterviewerId } });

    [Fact]
    public async Task A_status_change_emails_the_candidate_only_when_asked_to()
    {
        var id = await fx.NewCandidateAsync(fx.AdminId, fx.RoleId);
        await SwitchAsync(CandidateEmailTemplates.Rejection, on: true);

        // Switched on by an admin is not enough: the recruiter's box decides, and leaving it out means no.
        var quiet = await fx.NewCandidateAsync(fx.AdminId, fx.RoleId);
        await JsonAsync(await AddStatusAsync(quiet, new { status = "Reject", comment = "Internal: too junior" }));
        Assert.Empty(await LogAsync(quiet));

        await JsonAsync(await AddStatusAsync(id, new { status = "Reject", comment = "Internal: too junior", emailCandidate = true }));
        var email = Assert.Single(await LogAsync(id));
        Assert.Equal("Rejection", Str(email, "templateKey"));
        Assert.DoesNotContain("too junior", Str(email, "body")); // the comment is for colleagues
        Assert.DoesNotContain("{{", Str(email, "subject") + Str(email, "body"));
    }

    [Fact]
    public async Task A_refused_status_change_sends_nothing()
    {
        var id = await fx.NewCandidateAsync(fx.AdminId, fx.RoleId);
        var refused = await AddStatusAsync(id, new { status = "Hired", emailCandidate = true });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Empty(await LogAsync(id));
    }

    [Fact]
    public async Task An_unusable_email_address_does_not_fail_the_status_change()
    {
        var id = await fx.NewCandidateAsync(fx.AdminId, fx.RoleId, email: $"not-an-address-{Guid.NewGuid():N}");
        await JsonAsync(await AddStatusAsync(id, new { status = "Reject", comment = "x", emailCandidate = true }));
        Assert.Empty(await LogAsync(id));
    }

    [Fact]
    public async Task Application_received_follows_the_switch()
    {
        async Task<int> CreateAsync()
        {
            var stored = await fx.NewDraftAsync(fx.AdminId);
            var created = await JsonAsync(await fx.SendAsync(HttpMethod.Post, "/api/candidates", _admin, new
            {
                fullName = "Ada Lovelace", email = $"{Guid.NewGuid():N}@example.com", relevantExperience = "3 Years",
                roleAppliedOptionId = fx.RoleId, originalFileName = "cv.pdf", storedFileName = stored, fileType = "PDF",
                fileSizeBytes = 2048, initialStatus = "Uploaded",
            }));
            return created.GetProperty("id").GetInt32();
        }

        Assert.Empty(await LogAsync(await CreateAsync()));

        await SwitchAsync(CandidateEmailTemplates.ApplicationReceived, on: true);
        Assert.Equal("ApplicationReceived", Str(Assert.Single(await LogAsync(await CreateAsync())), "templateKey"));
    }

    [Fact]
    public async Task An_invited_candidate_hears_about_a_new_time_and_a_cancellation()
    {
        var id = await fx.NewCandidateAsync(fx.AdminId, fx.RoleId, status: "Call for Interview");
        var interview = await BookAsync(id, email: true);
        var invited = Assert.Single(await LogAsync(id));
        Assert.Contains(" UTC", Str(invited, "body"));
        Assert.Contains("45 minutes", Str(invited, "body"));

        var newTime = DateTime.UtcNow.AddDays(4);
        await JsonAsync(await RescheduleAsync(interview, newTime));
        var log = await LogAsync(id);
        Assert.Equal(2, log.Count);
        Assert.StartsWith("Updated: ", Str(log[0], "subject"));

        // The same time again (only the panel or notes changed) is not news to the candidate. A new length is.
        await JsonAsync(await RescheduleAsync(interview, newTime));
        Assert.Equal(2, (await LogAsync(id)).Count);
        await JsonAsync(await RescheduleAsync(interview, newTime, minutes: 60));
        Assert.Equal(3, (await LogAsync(id)).Count);

        await JsonAsync(await fx.SendAsync(HttpMethod.Post, $"/api/interviews/{interview}/cancel", _admin, new { reason = "Internal: budget" }));
        log = await LogAsync(id);
        Assert.Equal(4, log.Count);
        Assert.Equal("InterviewCancelled", Str(log[0], "templateKey"));
        Assert.DoesNotContain("budget", Str(log[0], "body"));
    }

    [Fact]
    public async Task A_candidate_who_was_never_invited_is_not_told_about_changes()
    {
        var id = await fx.NewCandidateAsync(fx.AdminId, fx.RoleId, status: "Call for Interview");
        var interview = await BookAsync(id, email: false);
        await JsonAsync(await RescheduleAsync(interview, DateTime.UtcNow.AddDays(4)));
        await JsonAsync(await fx.SendAsync(HttpMethod.Post, $"/api/interviews/{interview}/cancel", _admin, new { reason = "x" }));
        Assert.Empty(await LogAsync(id));
    }

    [Fact]
    public async Task A_recruiter_edits_a_draft_and_sends_it()
    {
        var id = await fx.NewCandidateAsync(fx.AdminId, fx.RoleId);
        var draft = await JsonAsync(await fx.SendAsync(HttpMethod.Get, $"/api/candidates/{id}/emails/draft?template=StatusUpdate", _admin));
        Assert.Contains("Uploaded", Str(draft, "body"));

        var log = await JsonAsync(await fx.SendAsync(HttpMethod.Post, $"/api/candidates/{id}/emails", _admin,
            new { templateKey = "StatusUpdate", subject = "Hello", body = "Edited" }));
        Assert.Equal("Edited", Str(log[0], "body"));

        async Task Refused(object body) => Assert.Equal(HttpStatusCode.BadRequest,
            (await fx.SendAsync(HttpMethod.Post, $"/api/candidates/{id}/emails", _admin, body)).StatusCode);
        await Refused(new { subject = "", body = "x" });
        await Refused(new { subject = "x", body = new string('x', CandidateEmailTemplates.MaxBodyLength + 1) });
        await Refused(new { templateKey = "Nope", subject = "x", body = "x" });
        await Refused(new { templateKey = "InterviewInvitation", subject = "x", body = "x" }); // nothing is booked
    }

    [Fact]
    public async Task A_template_with_a_tag_it_cannot_fill_is_refused()
    {
        var bad = await fx.SendAsync(HttpMethod.Put, "/api/config/candidate-emails/Rejection", _admin,
            new { subject = "x", body = "{{interview_datetime}}", enabled = true });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await fx.SendAsync(HttpMethod.Put, "/api/config/candidate-emails/Nope", _admin,
            new { subject = "x", body = "x", enabled = true })).StatusCode);
    }

    [Fact]
    public async Task Only_people_with_access_to_the_candidate_reach_its_emails()
    {
        var id = await fx.NewCandidateAsync(fx.AdminId);
        var own = await fx.NewCandidateAsync(fx.RecruiterId);
        var recruiter = await fx.LoginAsync(fx.RecruiterEmail);
        var interviewer = await fx.LoginAsync(fx.InterviewerEmail);
        var message = new { subject = "x", body = "x" };

        async Task Expect(HttpStatusCode code, HttpMethod method, string url, string? token, object? body = null) =>
            Assert.Equal(code, (body is null ? await fx.SendAsync(method, url, token) : await fx.SendAsync(method, url, token, body)).StatusCode);

        await Expect(HttpStatusCode.OK, HttpMethod.Get, $"/api/candidates/{own}/emails", recruiter);
        foreach (var (method, path, body) in new (HttpMethod, string, object?)[]
        {
            (HttpMethod.Get, "", null), (HttpMethod.Get, "/draft?template=StatusUpdate", null),
            (HttpMethod.Post, "", message), (HttpMethod.Post, "/1/resend", new { }),
        })
        {
            await Expect(HttpStatusCode.NotFound, method, $"/api/candidates/{id}/emails{path}", recruiter, body);
            await Expect(HttpStatusCode.Forbidden, method, $"/api/candidates/{id}/emails{path}", interviewer, body);
            await Expect(HttpStatusCode.Unauthorized, method, $"/api/candidates/{id}/emails{path}", null, body);
        }

        await Expect(HttpStatusCode.OK, HttpMethod.Get, "/api/candidates/email-options", recruiter);
        await Expect(HttpStatusCode.Forbidden, HttpMethod.Get, "/api/candidates/email-options", interviewer);
        await Expect(HttpStatusCode.Forbidden, HttpMethod.Get, "/api/config/candidate-emails", recruiter);
        await Expect(HttpStatusCode.Forbidden, HttpMethod.Put, "/api/config/candidate-emails/Rejection", recruiter, new { subject = "x", body = "x", enabled = true });
    }
}
