using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Recruitment.Gorilla.API.Models;
using Recruitment.Gorilla.Tests.Infrastructure;

namespace Recruitment.Gorilla.Tests;

/// <summary>Approving a draft checks what creating a candidate checks, and writes nothing when a check fails (#269).</summary>
[Collection(ApiCollection.Name)]
public class DraftApprovalValidationTests(ApiFixture fx)
{
    private static string NewEmail() => $"{Guid.NewGuid():N}@example.com";

    private Dictionary<string, object?> Valid(string? email = null) => new()
    {
        ["fullName"] = "Ada Lovelace", ["email"] = email ?? NewEmail(), ["relevantExperience"] = "3 Years", ["roleAppliedOptionId"] = fx.RoleId,
    };

    private async Task<(HttpStatusCode Status, string Body)> SendAsync(HttpMethod method, string url, object body, string? user = null)
    {
        var response = await fx.SendAsync(method, url, await fx.LoginAsync(user ?? fx.AdminEmail), body);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private Task<(HttpStatusCode Status, string Body)> ApproveAsync(int id, object body, string? user = null) =>
        SendAsync(HttpMethod.Post, $"/api/candidate-drafts/{id}/approve", body, user);

    /// <summary>Approves a new draft with <paramref name="changes"/> to a valid payload, expecting a refusal that leaves no trace.</summary>
    private async Task RefusedAsync(string reason, params (string Field, object? Value)[] changes)
    {
        var (id, stored) = await fx.NewPendingDraftAsync(fx.AdminId);
        var payload = Valid();
        foreach (var (field, value) in changes) payload[field] = value;

        var (status, body) = await ApproveAsync(id, payload);
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Contains(reason, body);
        await fx.WithDbAsync(async db =>
        {
            Assert.False(await db.CVFiles.AnyAsync(f => f.StoredFileName == stored));
            Assert.Equal("Pending", (await db.CandidateDrafts.SingleAsync(d => d.Id == id)).Status);
        });
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("ada@")]
    public Task An_invalid_email_is_refused(string email) => RefusedAsync("valid email", ("email", email));

    [Fact]
    public async Task A_referral_needs_its_referrer()
    {
        await RefusedAsync("reference name and a reference email", ("isReferred", true));
        await RefusedAsync("reference email is not a valid", ("isReferred", true), ("referenceName", "Omar"), ("referenceEmail", "nope"));
    }

    [Fact]
    public async Task Referrer_details_without_the_box_ticked_are_not_kept()
    {
        var (id, _) = await fx.NewPendingDraftAsync(fx.AdminId);
        var payload = Valid();
        payload["referenceName"] = "Omar";
        Assert.Equal(HttpStatusCode.OK, (await ApproveAsync(id, payload)).Status);
        await fx.WithDbAsync(async db => Assert.Null((await db.Candidates.SingleAsync(c => c.Email == (string)payload["email"]!)).ReferenceName));
    }

    [Fact]
    public async Task An_inactive_source_is_refused()
    {
        var source = new CandidateSourceOption { Name = $"Old-{Guid.NewGuid():N}", IsActive = false };
        await fx.WithDbAsync(db => { db.CandidateSourceOptions.Add(source); return db.SaveChangesAsync(); });
        await RefusedAsync("source is not a valid active option", ("sourceOptionId", source.Id));
    }

    public static TheoryData<string, int, string> Limits() => new()
    {
        { "phone", 50, "Phone" }, { "currentTitle", 200, "Current title" }, { "relevantExperience", 100, "Relevant experience" },
        { "location", 200, "Location" }, { "sourceDetail", 300, "Source detail" }, { "linkedInUrl", 500, "LinkedIn address" }, { "githubUrl", 500, "GitHub address" },
        { "gitLabUrl", 500, "GitLab address" }, { "portfolioUrl", 500, "Portfolio address" }, { "leetCodeUrl", 500, "LeetCode address" },
        { "codeforcesUrl", 500, "Codeforces address" }, { "hackerRankUrl", 500, "HackerRank address" },
    };

    [Theory]
    [MemberData(nameof(Limits))]
    public async Task A_value_fits_its_column_or_is_refused_by_name(string field, int max, string label)
    {
        await RefusedAsync($"{label} cannot be longer than {max} characters", (field, new string('x', max + 1)));

        var (id, _) = await fx.NewPendingDraftAsync(fx.AdminId);
        var payload = Valid();
        payload[field] = new string('x', max);
        Assert.Equal(HttpStatusCode.OK, (await ApproveAsync(id, payload)).Status);

        // Saving the draft has the same limit.
        var (other, _) = await fx.NewPendingDraftAsync(fx.AdminId);
        payload[field] = new string('x', max + 1);
        var (status, body) = await SendAsync(HttpMethod.Put, $"/api/candidate-drafts/{other}", payload);
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Contains(label, body);
    }

    [Fact]
    public async Task Referrer_id_education_and_experience_have_limits_too()
    {
        await RefusedAsync("Employee ID", ("isReferred", true), ("referenceName", "Omar"), ("referenceEmail", "o@x.co"), ("referenceEmployeeId", new string('1', 101)));
        await RefusedAsync("Education 2", ("educations", new[]
        {
            new { id = 1, degree = "BSc", institution = "BUET" }, new { id = 2, degree = new string('d', 201), institution = "BUET" },
        }));
        await RefusedAsync("Experience 1", ("experiences", new[] { new { id = 1, jobTitle = "Dev", company = new string('c', 201) } }));
    }

    // ----- Duplicates -----

    [Fact]
    public async Task A_duplicate_email_is_a_409_that_names_the_candidate_until_it_is_allowed()
    {
        var email = NewEmail();
        var existing = await fx.NewCandidateAsync(fx.AdminId, email: email);
        var (id, _) = await fx.NewPendingDraftAsync(fx.AdminId);

        var (status, body) = await ApproveAsync(id, Valid(email));
        Assert.Equal(HttpStatusCode.Conflict, status);
        Assert.Equal(existing, JsonDocument.Parse(body).RootElement.GetProperty("existing").GetProperty("id").GetInt32());
        await fx.WithDbAsync(async db => Assert.Equal(1, await db.Candidates.CountAsync(c => c.Email == email)));

        var allowed = Valid(email);
        allowed["allowDuplicate"] = true;
        Assert.Equal(HttpStatusCode.OK, (await ApproveAsync(id, allowed)).Status);
        await fx.WithDbAsync(async db => Assert.Equal(2, await db.Candidates.CountAsync(c => c.Email == email)));
    }

    [Fact]
    public async Task A_recruiter_is_told_of_a_duplicate_they_may_not_open_without_being_told_who()
    {
        var email = NewEmail();
        await fx.NewCandidateAsync(fx.AdminId, email: email);
        var role = await fx.NewRoleAsync(recruiterUserIds: fx.RecruiterId);
        var (id, _) = await fx.NewPendingDraftAsync(fx.RecruiterId);
        var payload = Valid(email);
        payload["roleAppliedOptionId"] = role;

        var (status, body) = await ApproveAsync(id, payload, fx.RecruiterEmail);
        Assert.Equal(HttpStatusCode.Conflict, status);
        Assert.Equal(JsonValueKind.Null, JsonDocument.Parse(body).RootElement.GetProperty("existing").ValueKind);
        Assert.DoesNotContain("Cand-", body);
    }

    // ----- Bulk -----

    [Fact]
    public async Task Bulk_approve_reports_every_draft_it_skipped_and_why()
    {
        async Task<int> Draft(string? name, string? email, Action<CandidateDraft>? change = null)
        {
            var (id, _) = await fx.NewPendingDraftAsync(fx.AdminId);
            await fx.WithDbAsync(async db =>
            {
                var d = await db.CandidateDrafts.SingleAsync(x => x.Id == id);
                (d.FullName, d.Email, d.RoleAppliedOptionId) = (name, email, fx.RoleId);
                change?.Invoke(d);
                await db.SaveChangesAsync();
            });
            return id;
        }

        var taken = NewEmail();
        await fx.NewCandidateAsync(fx.AdminId, email: taken);
        var shared = NewEmail();
        var good = await Draft("Good One", NewEmail());
        var duplicate = await Draft("Dup Licate", taken);
        var noEmail = await Draft("No Email", null);
        var badEmail = await Draft("Bad Email", "nope");
        var first = await Draft("First Twin", shared);
        var second = await Draft("Second Twin", shared); // a duplicate only once the first is approved
        var done = await Draft("Already Done", NewEmail(), d => d.Status = "Approved");

        var (status, body) = await SendAsync(HttpMethod.Post, "/api/candidate-drafts/bulk-approve",
            new { draftIds = new[] { good, duplicate, noEmail, badEmail, first, second, done, 999_999_999 } });
        Assert.Equal(HttpStatusCode.OK, status);
        var root = JsonDocument.Parse(body).RootElement;
        Assert.Equal(2, root.GetProperty("approvedCount").GetInt32());

        var skipped = root.GetProperty("skipped").EnumerateArray().ToDictionary(s => s.GetProperty("draftId").GetInt32(), s => s.GetProperty("reason").GetString()!);
        Assert.Equal(new[] { duplicate, noEmail, badEmail, second, done, 999_999_999 }.Order(), skipped.Keys.Order());
        Assert.Contains("already exists", skipped[duplicate]);
        Assert.Contains("already exists", skipped[second]);
        Assert.Contains("mail", skipped[noEmail]);
        Assert.Contains("valid email", skipped[badEmail]);
        Assert.Contains("already been approved", skipped[done]);
    }
}
