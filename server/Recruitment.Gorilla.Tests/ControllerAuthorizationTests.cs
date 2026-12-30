using System.Net;
using System.Text.Json;
using Recruitment.Gorilla.Tests.Infrastructure;

namespace Recruitment.Gorilla.Tests;

/// <summary>
/// Integration tests that exercise the real HTTP pipeline (JWT auth + [Authorize] attributes) —
/// the layer the direct service tests bypass. Asserts status codes per role.
/// </summary>
[Collection(ApiCollection.Name)]
public class ControllerAuthorizationTests(ApiFixture fx)
{
    private Task<string> TokenFor(string role) => fx.LoginAsync(role switch
    {
        "SuperAdmin" => fx.SuperAdminEmail,
        "Admin" => fx.AdminEmail,
        "Recruiter" => fx.RecruiterEmail,
        _ => fx.InterviewerEmail,
    });

    private async Task AssertStatus(string role, HttpMethod method, string url, HttpStatusCode expected)
    {
        var resp = await fx.SendAsync(method, url, await TokenFor(role));
        Assert.Equal(expected, resp.StatusCode);
    }

    // ---- Job opening field options: Admin or above ----

    [Theory]
    [InlineData("SuperAdmin", HttpStatusCode.OK)]
    [InlineData("Admin", HttpStatusCode.OK)]
    [InlineData("Recruiter", HttpStatusCode.Forbidden)]
    [InlineData("Interviewer", HttpStatusCode.Forbidden)]
    public Task Get_job_opening_options(string role, HttpStatusCode expected) =>
        AssertStatus(role, HttpMethod.Get, "/api/config/job-opening-options/location", expected);

    [Fact]
    public async Task Job_opening_options_reject_writes_from_recruiters_and_unknown_kinds()
    {
        await AssertStatus("Recruiter", HttpMethod.Post, "/api/config/job-opening-options/location", HttpStatusCode.Forbidden);
        await AssertStatus("Recruiter", HttpMethod.Delete, "/api/config/job-opening-options/priority/1", HttpStatusCode.Forbidden);
        await AssertStatus("Admin", HttpMethod.Get, "/api/config/job-opening-options/bogus", HttpStatusCode.NotFound);
        var anon = await fx.SendAsync(HttpMethod.Get, "/api/config/job-opening-options/location", token: null);
        Assert.Equal(HttpStatusCode.Unauthorized, anon.StatusCode);
    }

    // ---- Delete discarded drafts: CanWriteCandidate (Interviewer excluded) ----

    [Fact]
    public async Task Delete_discarded_drafts_is_blocked_for_interviewers_and_anonymous()
    {
        await AssertStatus("Interviewer", HttpMethod.Delete, "/api/candidate-drafts/1", HttpStatusCode.Forbidden);
        await AssertStatus("Interviewer", HttpMethod.Post, "/api/candidate-drafts/bulk-delete", HttpStatusCode.Forbidden);
        var anon = await fx.SendAsync(HttpMethod.Delete, "/api/candidate-drafts/1", token: null);
        Assert.Equal(HttpStatusCode.Unauthorized, anon.StatusCode);
    }

    [Fact]
    public async Task Delete_draft_returns_404_for_an_unknown_draft_to_a_recruiter()
    {
        await AssertStatus("Recruiter", HttpMethod.Delete, "/api/candidate-drafts/999999999", HttpStatusCode.NotFound);
    }

    // ---- Browse candidates: CanWriteCandidate (Interviewer excluded) ----

    [Theory]
    [InlineData("SuperAdmin", HttpStatusCode.OK)]
    [InlineData("Admin", HttpStatusCode.OK)]
    [InlineData("Recruiter", HttpStatusCode.OK)]
    [InlineData("Interviewer", HttpStatusCode.Forbidden)]
    public Task Get_candidates(string role, HttpStatusCode expected) =>
        AssertStatus(role, HttpMethod.Get, "/api/candidates", expected);

    [Theory]
    [InlineData("SuperAdmin", HttpStatusCode.OK)]
    [InlineData("Admin", HttpStatusCode.OK)]
    [InlineData("Recruiter", HttpStatusCode.OK)]
    [InlineData("Interviewer", HttpStatusCode.Forbidden)]
    public Task Get_role_options(string role, HttpStatusCode expected) =>
        AssertStatus(role, HttpMethod.Get, "/api/candidates/role-options", expected);

    // ---- Everyone's name and email, for the schedule forms: CanWriteCandidate (Interviewer excluded, #278) ----

    [Theory]
    [InlineData("SuperAdmin", HttpStatusCode.OK)]
    [InlineData("Admin", HttpStatusCode.OK)]
    [InlineData("Recruiter", HttpStatusCode.OK)]
    [InlineData("Interviewer", HttpStatusCode.Forbidden)]
    public Task Get_assignable_users(string role, HttpStatusCode expected) =>
        AssertStatus(role, HttpMethod.Get, "/api/interviews/assignable-users", expected);

    // ---- Candidate evaluation report: Recruiter+ (Interviewer 403); candidate-access-scoped ----
    // Admin+ reach any candidate (200); a Recruiter is authorized but this admin-owned, no-role
    // candidate is outside their access scope (404) — proving the scope, not an auth failure.

    [Theory]
    [InlineData("SuperAdmin", HttpStatusCode.OK)]
    [InlineData("Admin", HttpStatusCode.OK)]
    [InlineData("Recruiter", HttpStatusCode.NotFound)]
    [InlineData("Interviewer", HttpStatusCode.Forbidden)]
    public async Task Get_evaluation_report(string role, HttpStatusCode expected)
    {
        var id = await fx.NewCandidateAsync(fx.AdminId);
        await AssertStatus(role, HttpMethod.Get, $"/api/candidates/{id}/evaluation-report", expected);
    }

    // ---- Next status options: Recruiter+ (Interviewer 403); candidate-access-scoped ----
    // Was open to any authenticated role with no scope at all (#100): confirmed a candidate
    // exists, and narrowed its current status via the allowed-transitions list, to a caller who
    // gets 404/403 from the candidate endpoint itself.

    [Theory]
    [InlineData("SuperAdmin", HttpStatusCode.OK)]
    [InlineData("Admin", HttpStatusCode.OK)]
    [InlineData("Recruiter", HttpStatusCode.NotFound)]
    [InlineData("Interviewer", HttpStatusCode.Forbidden)]
    public async Task Get_next_status_options(string role, HttpStatusCode expected)
    {
        var id = await fx.NewCandidateAsync(fx.AdminId);
        await AssertStatus(role, HttpMethod.Get, $"/api/status-options/next/{id}", expected);
    }

    // ---- Offers ----
    // Creating an offer was role-gated but not scoped, so a Recruiter could raise one on any
    // candidate. Reviewing one was open to every Recruiter. The UI offered review only to Admin+.

    [Theory]
    [InlineData("SuperAdmin", HttpStatusCode.Created)]
    [InlineData("Admin", HttpStatusCode.Created)]
    [InlineData("Recruiter", HttpStatusCode.NotFound)] // authorized, but this candidate is out of scope
    [InlineData("Interviewer", HttpStatusCode.Forbidden)]
    public async Task Create_offer(string role, HttpStatusCode expected)
    {
        var candidateId = await fx.NewCandidateAsync(fx.AdminId, status: "Recommended");
        var resp = await fx.SendAsync(HttpMethod.Post, $"/api/candidates/{candidateId}/offers",
            await TokenFor(role), new { baseSalary = 90000 });
        Assert.Equal(expected, resp.StatusCode);
    }

    [Theory]
    [InlineData("SuperAdmin", HttpStatusCode.OK)]
    [InlineData("Admin", HttpStatusCode.OK)]
    [InlineData("Recruiter", HttpStatusCode.Forbidden)]
    [InlineData("Interviewer", HttpStatusCode.Forbidden)]
    public async Task Review_offer(string role, HttpStatusCode expected)
    {
        // A fresh offer per case, since a successful review changes its status.
        var candidateId = await fx.NewCandidateAsync(fx.AdminId, status: "Offer Preparation");
        var offerId = await fx.NewOfferAsync(candidateId, "PendingApproval");
        var resp = await fx.SendAsync(HttpMethod.Post, $"/api/candidates/{candidateId}/offers/{offerId}/review",
            await TokenFor(role), new { decision = "Approved" });
        Assert.Equal(expected, resp.StatusCode);
    }

    [Fact]
    public async Task Reviewing_an_offer_not_awaiting_approval_is_a_conflict()
    {
        var candidateId = await fx.NewCandidateAsync(fx.AdminId);
        var offerId = await fx.NewOfferAsync(candidateId, "Draft");
        var resp = await fx.SendAsync(HttpMethod.Post, $"/api/candidates/{candidateId}/offers/{offerId}/review",
            await TokenFor("Admin"), new { decision = "Approved" });
        Assert.Equal(HttpStatusCode.Conflict, resp.StatusCode);
    }

    // ---- Email / SMTP settings: SuperAdmin only ----

    [Theory]
    [InlineData("SuperAdmin", HttpStatusCode.OK)]
    [InlineData("Admin", HttpStatusCode.Forbidden)]
    [InlineData("Recruiter", HttpStatusCode.Forbidden)]
    [InlineData("Interviewer", HttpStatusCode.Forbidden)]
    public Task Get_email_settings(string role, HttpStatusCode expected) =>
        AssertStatus(role, HttpMethod.Get, "/api/config/email", expected);

    [Fact]
    public async Task Email_settings_write_is_super_admin_only()
    {
        await AssertStatus("Admin", HttpMethod.Put, "/api/config/email", HttpStatusCode.Forbidden);
        await AssertStatus("Interviewer", HttpMethod.Post, "/api/config/email/test", HttpStatusCode.Forbidden);
        var anon = await fx.SendAsync(HttpMethod.Get, "/api/config/email", token: null);
        Assert.Equal(HttpStatusCode.Unauthorized, anon.StatusCode);
    }

    // ---- Email delivery log: SuperAdmin only ----

    [Theory]
    [InlineData("SuperAdmin", HttpStatusCode.OK)]
    [InlineData("Admin", HttpStatusCode.Forbidden)]
    [InlineData("Recruiter", HttpStatusCode.Forbidden)]
    [InlineData("Interviewer", HttpStatusCode.Forbidden)]
    public Task Get_email_outbox(string role, HttpStatusCode expected) =>
        AssertStatus(role, HttpMethod.Get, "/api/config/email/outbox", expected);

    [Fact]
    public async Task Resending_an_email_is_super_admin_only()
    {
        await AssertStatus("Admin", HttpMethod.Post, "/api/config/email/outbox/1/resend", HttpStatusCode.Forbidden);
        await AssertStatus("Recruiter", HttpMethod.Post, "/api/config/email/outbox/1/resend", HttpStatusCode.Forbidden);
        await AssertStatus("Interviewer", HttpMethod.Post, "/api/config/email/outbox/1/resend", HttpStatusCode.Forbidden);
        var anon = await fx.SendAsync(HttpMethod.Post, "/api/config/email/outbox/1/resend", token: null);
        Assert.Equal(HttpStatusCode.Unauthorized, anon.StatusCode);
    }

    [Fact]
    public async Task Resending_an_unknown_email_is_not_found()
    {
        var resp = await fx.SendAsync(HttpMethod.Post, "/api/config/email/outbox/999999999/resend", await TokenFor("SuperAdmin"));
        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
    }

    // ---- Slack settings: SuperAdmin only ----

    [Theory]
    [InlineData("SuperAdmin", HttpStatusCode.OK)]
    [InlineData("Admin", HttpStatusCode.Forbidden)]
    [InlineData("Recruiter", HttpStatusCode.Forbidden)]
    [InlineData("Interviewer", HttpStatusCode.Forbidden)]
    public Task Get_slack_settings(string role, HttpStatusCode expected) =>
        AssertStatus(role, HttpMethod.Get, "/api/config/slack", expected);

    [Fact]
    public async Task Slack_settings_write_is_super_admin_only()
    {
        await AssertStatus("Admin", HttpMethod.Put, "/api/config/slack", HttpStatusCode.Forbidden);
        await AssertStatus("Recruiter", HttpMethod.Put, "/api/config/slack", HttpStatusCode.Forbidden);
        await AssertStatus("Admin", HttpMethod.Post, "/api/config/slack/test", HttpStatusCode.Forbidden);
        await AssertStatus("Interviewer", HttpMethod.Post, "/api/config/slack/test", HttpStatusCode.Forbidden);
        var anon = await fx.SendAsync(HttpMethod.Get, "/api/config/slack", token: null);
        Assert.Equal(HttpStatusCode.Unauthorized, anon.StatusCode);
    }

    // ---- JSON candidate import: Admin and Super Admin ----

    [Theory]
    [InlineData("SuperAdmin", HttpStatusCode.OK)]
    [InlineData("Admin", HttpStatusCode.OK)]
    [InlineData("Recruiter", HttpStatusCode.Forbidden)]
    [InlineData("Interviewer", HttpStatusCode.Forbidden)]
    public Task Get_import_template(string role, HttpStatusCode expected) =>
        AssertStatus(role, HttpMethod.Get, "/api/candidate-import/template", expected);

    // A body that would import, so the role is what decides the answer. Recruiter can write
    // candidates everywhere else; this endpoint is one place they can't.
    [Theory]
    [InlineData("SuperAdmin", HttpStatusCode.OK)]
    [InlineData("Admin", HttpStatusCode.OK)]
    [InlineData("Recruiter", HttpStatusCode.Forbidden)]
    [InlineData("Interviewer", HttpStatusCode.Forbidden)]
    public async Task Post_import_entry(string role, HttpStatusCode expected)
    {
        var name = $"auth_{Guid.NewGuid():N}.pdf";
        var file = new ByteArrayContent(ApiFixture.MinimalPdf($"Auth {Guid.NewGuid()}"));
        file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");
        var form = new MultipartFormDataContent
        {
            { new StringContent($$"""{ "cvFileName": "{{name}}", "fullName": "Auth Probe", "email": "{{Guid.NewGuid():N}}@test.com" }"""), "entry" },
            { file, "file", name },
            { new StringContent(fx.RoleId.ToString()), "roleAppliedOptionId" },
        };

        var resp = await fx.SendMultipartAsync("/api/candidate-import", await TokenFor(role), form);

        Assert.Equal(expected, resp.StatusCode);
        if (resp.IsSuccessStatusCode)
        {
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            fx.DeleteStoredUpload(doc.RootElement.GetProperty("draft").GetProperty("storedFileName").GetString()!);
        }
    }

    // ---- CV upload: Admin and Recruiter can write candidates ----

    [Theory]
    [InlineData("SuperAdmin", HttpStatusCode.OK)]
    [InlineData("Admin", HttpStatusCode.OK)]
    [InlineData("Recruiter", HttpStatusCode.OK)]
    [InlineData("Interviewer", HttpStatusCode.Forbidden)]
    public async Task Post_cv_upload(string role, HttpStatusCode expected)
    {
        var roleId = await fx.NewRoleAsync(recruiterUserIds: [fx.RecruiterId]);
        var name = $"cvupload_auth_{Guid.NewGuid():N}.pdf";
        var file = new ByteArrayContent(ApiFixture.MinimalPdf($"Auth {Guid.NewGuid()}"));
        file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");
        var form = new MultipartFormDataContent
        {
            { file, "file", name },
            { new StringContent(roleId.ToString()), "roleAppliedOptionId" },
        };

        var resp = await fx.SendMultipartAsync("/api/cvupload", await TokenFor(role), form);

        Assert.Equal(expected, resp.StatusCode);
        if (resp.IsSuccessStatusCode)
        {
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            fx.DeleteStoredUpload(doc.RootElement.GetProperty("storedFileName").GetString()!);
        }
    }

    [Fact]
    public async Task Cv_upload_refuses_anonymous_callers()
    {
        var anon = await fx.SendMultipartAsync("/api/cvupload", token: null, new MultipartFormDataContent());
        Assert.Equal(HttpStatusCode.Unauthorized, anon.StatusCode);
    }

    [Fact]
    public async Task Import_endpoints_refuse_anonymous_callers()
    {
        var template = await fx.SendAsync(HttpMethod.Get, "/api/candidate-import/template", token: null);
        var import = await fx.SendMultipartAsync("/api/candidate-import", token: null, new MultipartFormDataContent());
        Assert.Equal(HttpStatusCode.Unauthorized, template.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, import.StatusCode);
    }

    // ---- Configuration management: Admin+ ----

    [Theory]
    [InlineData("SuperAdmin", HttpStatusCode.OK)]
    [InlineData("Admin", HttpStatusCode.OK)]
    [InlineData("Recruiter", HttpStatusCode.Forbidden)]
    [InlineData("Interviewer", HttpStatusCode.Forbidden)]
    public Task Get_config_roles(string role, HttpStatusCode expected) =>
        AssertStatus(role, HttpMethod.Get, "/api/config/roles", expected);

    [Theory]
    [InlineData("SuperAdmin", HttpStatusCode.OK)]
    [InlineData("Admin", HttpStatusCode.OK)]
    [InlineData("Recruiter", HttpStatusCode.Forbidden)]
    [InlineData("Interviewer", HttpStatusCode.Forbidden)]
    public Task Get_recruiter_options(string role, HttpStatusCode expected) =>
        AssertStatus(role, HttpMethod.Get, "/api/config/recruiter-options", expected);

    [Theory]
    [InlineData("SuperAdmin", HttpStatusCode.OK)]
    [InlineData("Admin", HttpStatusCode.OK)]
    [InlineData("Recruiter", HttpStatusCode.Forbidden)]
    [InlineData("Interviewer", HttpStatusCode.Forbidden)]
    public Task Get_config_sources(string role, HttpStatusCode expected) =>
        AssertStatus(role, HttpMethod.Get, "/api/config/sources", expected);

    // The candidate-facing read is wider than /config/*: Recruiters need it to fill the form.
    [Theory]
    [InlineData("SuperAdmin", HttpStatusCode.OK)]
    [InlineData("Admin", HttpStatusCode.OK)]
    [InlineData("Recruiter", HttpStatusCode.OK)]
    [InlineData("Interviewer", HttpStatusCode.Forbidden)]
    public Task Get_source_options(string role, HttpStatusCode expected) =>
        AssertStatus(role, HttpMethod.Get, "/api/candidates/source-options", expected);

    // ---- Audit trail: Admin+ ----

    [Theory]
    [InlineData("SuperAdmin", HttpStatusCode.OK)]
    [InlineData("Admin", HttpStatusCode.OK)]
    [InlineData("Recruiter", HttpStatusCode.Forbidden)]
    [InlineData("Interviewer", HttpStatusCode.Forbidden)]
    public Task Get_audit(string role, HttpStatusCode expected) =>
        AssertStatus(role, HttpMethod.Get, "/api/audit", expected);

    // ---- Shared reads: any authenticated role ----

    [Theory]
    [InlineData("SuperAdmin")]
    [InlineData("Admin")]
    [InlineData("Recruiter")]
    [InlineData("Interviewer")]
    public async Task Shared_reads_are_allowed_for_every_role(string role)
    {
        await AssertStatus(role, HttpMethod.Get, "/api/interviews/types", HttpStatusCode.OK);
        await AssertStatus(role, HttpMethod.Get, "/api/dashboard/kpis", HttpStatusCode.OK);
        await AssertStatus(role, HttpMethod.Get, "/api/dashboard/applications-summary?days=7", HttpStatusCode.OK);
    }

    // ---- Interview reschedule / cancel: the controller's first /api/interviews writes (#173) ----

    [Theory]
    [InlineData("Interviewer", HttpStatusCode.Forbidden)]
    // No such interview, but the caller is allowed through the role gate to find that out.
    [InlineData("Recruiter", HttpStatusCode.NotFound)]
    [InlineData("Admin", HttpStatusCode.NotFound)]
    [InlineData("SuperAdmin", HttpStatusCode.NotFound)]
    public async Task Reschedule_is_closed_to_interviewers(string role, HttpStatusCode expected)
    {
        var body = new
        {
            scheduledAt = DateTime.UtcNow.AddDays(3),
            durationMinutes = 60,
            notes = (string?)null,
            interviewerUserIds = new[] { 1 },
            interviewTypeOptionIds = Array.Empty<int>(),
            reason = "moved",
        };
        var resp = await fx.SendAsync(HttpMethod.Put, "/api/interviews/999999", await TokenFor(role), body);
        Assert.Equal(expected, resp.StatusCode);
    }

    [Theory]
    [InlineData("Interviewer", HttpStatusCode.Forbidden)]
    [InlineData("Recruiter", HttpStatusCode.NotFound)]
    [InlineData("Admin", HttpStatusCode.NotFound)]
    [InlineData("SuperAdmin", HttpStatusCode.NotFound)]
    public async Task Cancel_is_closed_to_interviewers(string role, HttpStatusCode expected)
    {
        var resp = await fx.SendAsync(
            HttpMethod.Post, "/api/interviews/999999/cancel", await TokenFor(role), new { reason = "called off" });
        Assert.Equal(expected, resp.StatusCode);
    }

    [Theory]
    [InlineData("Interviewer", HttpStatusCode.Forbidden)]
    [InlineData("Recruiter", HttpStatusCode.NotFound)]
    [InlineData("Admin", HttpStatusCode.NotFound)]
    public Task Interview_schedule_read_is_closed_to_interviewers(string role, HttpStatusCode expected) =>
        AssertStatus(role, HttpMethod.Get, "/api/interviews/999999/schedule", expected);

    [Fact]
    public async Task Interview_writes_reject_anonymous()
    {
        foreach (var (method, url) in new[]
        {
            (HttpMethod.Get, "/api/interviews/1/schedule"),
            (HttpMethod.Put, "/api/interviews/1"),
            (HttpMethod.Post, "/api/interviews/1/cancel"),
        })
        {
            var resp = await fx.SendAsync(method, url, token: null);
            Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
        }
    }

    // ---- User guide: any authenticated role, content cut to the caller's edition ----

    [Theory]
    [InlineData("Interviewer", "interviewer")]
    [InlineData("Recruiter", "recruiter")]
    [InlineData("Admin", "admin")]
    [InlineData("SuperAdmin", "superadmin")]
    public async Task Get_user_guide_returns_the_callers_edition(string role, string expectedEdition)
    {
        var resp = await fx.SendAsync(HttpMethod.Get, "/api/user-guide", await TokenFor(role));
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);

        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        Assert.Equal(expectedEdition, doc.RootElement.GetProperty("edition").GetString());
    }

    // ---- Default-deny: no token → 401 ----

    [Theory]
    [InlineData("/api/candidates")]
    [InlineData("/api/config/roles")]
    [InlineData("/api/config/sources")]
    [InlineData("/api/candidates/source-options")]
    [InlineData("/api/interviews/types")]
    [InlineData("/api/dashboard/kpis")]
    [InlineData("/api/dashboard/applications-summary")]
    [InlineData("/api/audit")]
    [InlineData("/api/user-guide")]
    public async Task Protected_endpoints_reject_anonymous(string url)
    {
        var resp = await fx.SendAsync(HttpMethod.Get, url, token: null);
        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
    }

    // ---- Delete candidate: Admin/SuperAdmin only ----

    [Theory]
    [InlineData("SuperAdmin", HttpStatusCode.NoContent)]
    [InlineData("Admin", HttpStatusCode.NoContent)]
    [InlineData("Recruiter", HttpStatusCode.Forbidden)]
    [InlineData("Interviewer", HttpStatusCode.Forbidden)]
    public async Task Delete_candidate_is_admin_only(string role, HttpStatusCode expected)
    {
        var id = await fx.NewCandidateAsync(fx.AdminId);
        await AssertStatus(role, HttpMethod.Delete, $"/api/candidates/{id}", expected);
    }

    // ---- Delete role: SuperAdmin only (200), Admin forbidden ----

    [Fact]
    public async Task Delete_role_super_admin_succeeds()
    {
        var id = await fx.NewRoleAsync();
        await AssertStatus("SuperAdmin", HttpMethod.Delete, $"/api/config/roles/{id}", HttpStatusCode.OK);
    }

    [Fact]
    public async Task Delete_role_admin_is_forbidden()
    {
        var id = await fx.NewRoleAsync();
        await AssertStatus("Admin", HttpMethod.Delete, $"/api/config/roles/{id}", HttpStatusCode.Forbidden);
    }

    // ---- Evaluation rubrics authorization ----

    [Theory]
    [InlineData("SuperAdmin", HttpStatusCode.OK)]
    [InlineData("Admin", HttpStatusCode.OK)]
    [InlineData("Recruiter", HttpStatusCode.OK)]
    [InlineData("Interviewer", HttpStatusCode.OK)]
    public Task Get_evaluation_rubrics(string role, HttpStatusCode expected) =>
        AssertStatus(role, HttpMethod.Get, "/api/evaluation-rubrics", expected);

    [Theory]
    [InlineData("SuperAdmin", HttpStatusCode.UnsupportedMediaType)]
    [InlineData("Admin", HttpStatusCode.UnsupportedMediaType)]
    [InlineData("Recruiter", HttpStatusCode.Forbidden)]
    [InlineData("Interviewer", HttpStatusCode.Forbidden)]
    public Task Post_evaluation_rubric_authorized_roles(string role, HttpStatusCode expected) =>
        AssertStatus(role, HttpMethod.Post, "/api/evaluation-rubrics", expected);

    // ---- Analytics authorization: CanWriteCandidate (SuperAdmin, Admin, Recruiter) ----

    [Theory]
    [InlineData("SuperAdmin", HttpStatusCode.OK)]
    [InlineData("Admin", HttpStatusCode.OK)]
    [InlineData("Recruiter", HttpStatusCode.OK)]
    [InlineData("Interviewer", HttpStatusCode.Forbidden)]
    public Task Get_analytics_authorized_roles(string role, HttpStatusCode expected) =>
        AssertStatus(role, HttpMethod.Get, "/api/analytics", expected);

    // ---- Audit recording is wired: an action produces a queryable row ----

    [Fact]
    public async Task Deleting_a_candidate_writes_an_audit_row()
    {
        var token = await TokenFor("SuperAdmin");
        var id = await fx.NewCandidateAsync(fx.AdminId);

        var del = await fx.SendAsync(HttpMethod.Delete, $"/api/candidates/{id}", token);
        Assert.Equal(HttpStatusCode.NoContent, del.StatusCode);

        var found = false;
        for (var i = 0; i < 10 && !found; i++)
        {
            await Task.Delay(50);
            var resp = await fx.SendAsync(HttpMethod.Get,
                "/api/audit?entityType=Candidate&action=Deleted&pageSize=200", token);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            found = doc.RootElement.GetProperty("items").EnumerateArray().Any(e =>
                e.GetProperty("action").GetString() == "Candidate.Deleted" &&
                e.GetProperty("entityId").ValueKind == JsonValueKind.Number &&
                e.GetProperty("entityId").GetInt32() == id);
        }

        Assert.True(found, "expected a Candidate.Deleted audit row for the deleted candidate");
    }

    // ---- Re-estimate relevant experience from roles: CanWriteCandidate (Interviewer excluded) ----

    [Theory]
    [InlineData("SuperAdmin", HttpStatusCode.OK)]
    [InlineData("Admin", HttpStatusCode.OK)]
    [InlineData("Recruiter", HttpStatusCode.OK)]
    [InlineData("Interviewer", HttpStatusCode.Forbidden)]
    public async Task Estimate_draft_experience(string role, HttpStatusCode expected)
    {
        var resp = await fx.SendAsync(HttpMethod.Post, "/api/candidate-drafts/estimate-experience",
            await TokenFor(role), new { experiences = Array.Empty<object>() });
        Assert.Equal(expected, resp.StatusCode);
    }

    [Fact]
    public async Task Estimate_draft_experience_rejects_anonymous_callers()
    {
        var resp = await fx.SendAsync(HttpMethod.Post, "/api/candidate-drafts/estimate-experience",
            token: null, new { experiences = Array.Empty<object>() });
        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
    }

    // The employee lookup (#157): recruiters use it, interviewers never see candidates' referrers, and the connection
    // holds a credential, so only a Super Admin reaches it.
    [Theory]
    [InlineData("SuperAdmin", HttpStatusCode.OK, HttpStatusCode.OK)]
    [InlineData("Admin", HttpStatusCode.OK, HttpStatusCode.Forbidden)]
    [InlineData("Recruiter", HttpStatusCode.OK, HttpStatusCode.Forbidden)]
    [InlineData("Interviewer", HttpStatusCode.Forbidden, HttpStatusCode.Forbidden)]
    [InlineData(null, HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized)]
    public async Task Employee_directory_endpoints(string? role, HttpStatusCode lookup, HttpStatusCode settings)
    {
        var token = role is null ? null : await TokenFor(role);
        foreach (var url in new[] { "/api/candidates/referrer-options?q=nusrat", "/api/candidates/referrer-options/AJ-1" })
        {
            var resp = await fx.SendAsync(HttpMethod.Get, url, token);
            Assert.Equal(lookup, resp.StatusCode);
            if (lookup == HttpStatusCode.OK) Assert.Contains("not_configured", await resp.Content.ReadAsStringAsync());
        }
        Assert.Equal(settings, (await fx.SendAsync(HttpMethod.Get, "/api/config/hr-directory", token)).StatusCode);
        Assert.Equal(settings, (await fx.SendAsync(HttpMethod.Post, "/api/config/hr-directory/test", token)).StatusCode);
        Assert.Equal(settings, (await fx.SendAsync(HttpMethod.Put, "/api/config/hr-directory", token,
            new { enabled = false, baseUrl = "", apiKey = "" })).StatusCode);
    }

    // Scorecards (#165): the interview has one interviewer, who has not submitted, so nobody has a scorecard to read yet
    // except Admins, who may read the (empty) list. Everyone else gets the same 404 as for a missing interview.
    [Theory]
    [InlineData("SuperAdmin", HttpStatusCode.NotFound, HttpStatusCode.OK, HttpStatusCode.NotFound)]
    [InlineData("Admin", HttpStatusCode.NotFound, HttpStatusCode.OK, HttpStatusCode.NotFound)]
    [InlineData("Recruiter", HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound)]
    [InlineData("Interviewer", HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.OK)]
    [InlineData(null, HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized)]
    public async Task Scorecard_endpoints(string? role, HttpStatusCode own, HttpStatusCode all, HttpStatusCode preview)
    {
        var id = await fx.NewInterviewWithHistoryAsync();
        var token = role is null ? null : await TokenFor(role);
        Assert.Equal(own, (await fx.SendAsync(HttpMethod.Get, $"/api/interviews/{id}/scorecard", token)).StatusCode);
        Assert.Equal(all, (await fx.SendAsync(HttpMethod.Get, $"/api/interviews/{id}/scorecards", token)).StatusCode);
        Assert.Equal(preview, (await fx.SendAsync(HttpMethod.Post, $"/api/interviews/{id}/scorecard/preview", token,
            new { items = new[] { new { criterionKey = "TeamDynamics", rating = 4 } } })).StatusCode);
    }
}
