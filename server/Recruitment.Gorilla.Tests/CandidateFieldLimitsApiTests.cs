using System.Net;
using Microsoft.EntityFrameworkCore;
using Recruitment.Gorilla.API.Models;
using Recruitment.Gorilla.Tests.Infrastructure;

namespace Recruitment.Gorilla.Tests;

/// <summary>A value longer than its column is a 400 naming the field, not a database error, and nothing is saved (#270).</summary>
[Collection(ApiCollection.Name)]
public class CandidateFieldLimitsApiTests(ApiFixture fx)
{
    private Dictionary<string, object?> Valid(string? stored = null)
    {
        var payload = new Dictionary<string, object?>
        {
            ["fullName"] = "Ada Lovelace", ["email"] = $"{Guid.NewGuid():N}@example.com", ["relevantExperience"] = "3 Years",
            ["roleAppliedOptionId"] = fx.RoleId, ["isReferred"] = true, ["referenceName"] = "Omar", ["referenceEmail"] = "omar@example.com",
        };
        if (stored is null) return payload;
        payload["storedFileName"] = stored;
        payload["originalFileName"] = "cv.pdf";
        payload["fileType"] = "PDF";
        payload["initialStatus"] = "Uploaded";
        return payload;
    }

    private async Task<(HttpStatusCode Status, string Body)> SendAsync(HttpMethod method, string url, object body)
    {
        var response = await fx.SendAsync(method, url, await fx.LoginAsync(fx.AdminEmail), body);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    public static TheoryData<string, int, string> Limits() => new()
    {
        { "phone", 50, "Phone" }, { "currentTitle", 200, "Current title" }, { "relevantExperience", 100, "Relevant experience" },
        { "location", 200, "Location" }, { "sourceDetail", 300, "Source detail" }, { "linkedInUrl", 500, "LinkedIn address" },
        { "githubUrl", 500, "GitHub address" }, { "gitLabUrl", 500, "GitLab address" }, { "portfolioUrl", 500, "Portfolio address" },
        { "leetCodeUrl", 500, "LeetCode address" }, { "codeforcesUrl", 500, "Codeforces address" }, { "hackerRankUrl", 500, "HackerRank address" },
        { "appliedRole", 150, "Applied role" }, { "referenceEmployeeId", 100, "Employee ID" },
    };

    [Theory]
    [MemberData(nameof(Limits))]
    public async Task Create_and_update_refuse_a_value_over_its_limit(string field, int max, string label)
    {
        var expected = $"{label} cannot be longer than {max} characters.";
        var (_, stored) = await fx.NewPendingDraftAsync(fx.AdminId);

        var create = Valid(stored);
        create[field] = new string('x', max + 1);
        var (status, body) = await SendAsync(HttpMethod.Post, "/api/candidates", create);
        Assert.Equal((HttpStatusCode.BadRequest, expected), (status, body));
        await fx.WithDbAsync(async db => Assert.False(await db.Candidates.AnyAsync(c => c.Email == (string)create["email"]!)));

        // Exactly at the limit is stored, spaces around it aside.
        create[field] = $"  {new string('x', max)}  ";
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(HttpMethod.Post, "/api/candidates", create)).Status);

        var id = await fx.NewCandidateAsync(fx.AdminId);
        var update = Valid();
        update[field] = new string('x', max + 1);
        (status, body) = await SendAsync(HttpMethod.Put, $"/api/candidates/{id}", update);
        Assert.Equal((HttpStatusCode.BadRequest, expected), (status, body));
        await fx.WithDbAsync(async db => Assert.NotEqual((string)update["email"]!, (await db.Candidates.SingleAsync(c => c.Id == id)).Email));

        update[field] = $"  {new string('x', max)}  ";
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Put, $"/api/candidates/{id}", update)).Status);
    }

    [Fact]
    public async Task Education_and_experience_rows_have_limits_too()
    {
        var id = await fx.NewCandidateAsync(fx.AdminId);
        foreach (var (field, rows, expected) in new (string, object, string)[]
                 {
                     ("educations", new[] { new { id = 1, degree = new string('d', 201), institution = "BUET" } }, "Education 1"),
                     ("experiences", new[] { new { id = 1, jobTitle = "Dev", company = new string('c', 201) } }, "Experience 1"),
                 })
        {
            var (_, stored) = await fx.NewPendingDraftAsync(fx.AdminId);
            foreach (var (method, url, payload) in new[]
                     {
                         (HttpMethod.Post, "/api/candidates", Valid(stored)), (HttpMethod.Put, $"/api/candidates/{id}", Valid()),
                     })
            {
                payload[field] = rows;
                var (status, body) = await SendAsync(method, url, payload);
                Assert.Equal(HttpStatusCode.BadRequest, status);
                Assert.Contains(expected, body);
            }
        }
    }

    [Theory]
    [InlineData("taskDetails", "Task details")]
    [InlineData("submissionUrl", "Submission link")]
    public async Task A_status_change_refuses_text_over_its_limit(string field, string label)
    {
        var id = await fx.NewCandidateAsync(fx.AdminId);
        var next = "";
        await fx.WithDbAsync(async db => next = await db.StatusTransitions
            .Where(t => t.IsActive && t.FromStatusOption.Name == "Uploaded" && t.ToStatusOption.IsActive)
            .OrderBy(t => t.Id).Select(t => t.ToStatusOption.Name).FirstAsync());

        var payload = new Dictionary<string, object?> { ["status"] = next, ["comment"] = "ok", [field] = new string('x', 1001) };
        var (status, body) = await SendAsync(HttpMethod.Post, $"/api/candidates/{id}/status", payload);
        Assert.Equal((HttpStatusCode.BadRequest, $"{label} cannot be longer than 1000 characters."), (status, body));
        await fx.WithDbAsync(async db =>
        {
            Assert.Equal("Uploaded", (await db.Candidates.SingleAsync(c => c.Id == id)).CurrentStatus);
            Assert.False(await db.StatusHistories.AnyAsync(h => h.CandidateId == id));
        });
    }

    [Fact]
    public async Task The_reason_for_a_past_interview_time_has_a_limit()
    {
        var id = await fx.NewCandidateAsync(fx.AdminId, status: "Call for Interview");
        await fx.WithDbAsync(db => db.Candidates.Where(c => c.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.CreatedAt, DateTime.UtcNow.AddDays(-5))));
        var response = await fx.SendAsync(HttpMethod.Post, $"/api/candidates/{id}/status", await fx.LoginAsync(fx.SuperAdminEmail), new
        {
            status = "Interview Scheduled", comment = new string('r', 1001), interviewAt = DateTime.UtcNow.AddDays(-1),
            interviewerUserIds = new[] { fx.InterviewerId },
        });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Reason cannot be longer than 1000", await response.Content.ReadAsStringAsync());
        await fx.WithDbAsync(async db => Assert.False(await db.Interviews.AnyAsync(i => i.CandidateId == id)));
    }
}
