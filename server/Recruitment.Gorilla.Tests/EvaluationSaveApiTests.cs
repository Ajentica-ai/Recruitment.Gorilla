using System.Net;
using Microsoft.EntityFrameworkCore;
using Recruitment.Gorilla.API.Auth;
using Recruitment.Gorilla.Tests.Infrastructure;

namespace Recruitment.Gorilla.Tests;

/// <summary>Saving an evaluation never ends in a database error, and a submit tells people once (#271).</summary>
[Collection(ApiCollection.Name)]
public class EvaluationSaveApiTests(ApiFixture fx)
{
    private const int Rounds = 5; // the races below lose only some of the time

    private async Task<(string Key, int CandidateId, int InterviewId)> NewInterviewAsync(params int[] panel)
    {
        var key = $"K{Guid.NewGuid():N}"[..20];
        var candidateId = await fx.NewCandidateAsync(fx.AdminId, await fx.NewRoleWithRubricAsync(key));
        return (key, candidateId, await fx.NewInterviewAsync(candidateId, panel.Length > 0 ? panel : [fx.InterviewerId]));
    }

    private static object Payload(string key, bool submit = false, string? comment = "fine", string recommendation = "Recommended", string? other = null, int copies = 1) => new
    {
        generalAssessment = "ok", recommendation, recommendationOther = other, overallRating = 4, submit,
        items = Enumerable.Repeat(new { criterionKey = key, rating = 4, comment }, copies).ToArray(),
    };

    private async Task<(HttpStatusCode Status, string Body)> SaveAsync(int interviewId, object payload, string? token = null)
    {
        var response = await fx.SendAsync(HttpMethod.Put, $"/api/interviews/{interviewId}/evaluation", token ?? await fx.LoginAsync(fx.InterviewerEmail), payload);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Text_over_its_limit_and_a_repeated_criterion_are_refused_with_the_reason()
    {
        var (key, _, id) = await NewInterviewAsync();
        foreach (var (payload, reason) in new[]
                 {
                     (Payload(key, comment: new string('x', 1001)), "cannot exceed 1000 characters"),
                     (Payload(key, recommendation: "Other", other: new string('x', 1001)), "recommendation text cannot exceed 1000 characters"),
                     (Payload(key, copies: 2), "more than once"),
                 })
        {
            var (status, body) = await SaveAsync(id, payload);
            Assert.Equal(HttpStatusCode.BadRequest, status);
            Assert.Contains(reason, body);
        }
        await fx.WithDbAsync(async db => Assert.False(await db.InterviewEvaluations.AnyAsync(e => e.InterviewId == id)));

        Assert.Equal(HttpStatusCode.OK, (await SaveAsync(id, Payload(key, comment: new string('x', 1000), recommendation: "Other", other: new string('y', 1000)))).Status);
    }

    [Fact]
    public async Task Parallel_first_saves_leave_one_evaluation()
    {
        var token = await fx.LoginAsync(fx.InterviewerEmail);
        for (var round = 0; round < Rounds; round++)
        {
            var (key, _, id) = await NewInterviewAsync();
            var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => SaveAsync(id, Payload(key), token)));

            Assert.All(results, r => Assert.Equal(HttpStatusCode.OK, r.Status));
            await fx.WithDbAsync(async db =>
            {
                var saved = await db.InterviewEvaluations.Include(e => e.Items).SingleAsync(e => e.InterviewId == id);
                Assert.Single(saved.Items);
            });
        }
    }

    [Fact]
    public async Task A_double_submit_is_one_submit_with_one_set_of_notifications()
    {
        var token = await fx.LoginAsync(fx.InterviewerEmail);
        for (var round = 0; round < Rounds; round++)
        {
            var (key, candidateId, id) = await NewInterviewAsync();
            await fx.WithDbAsync(db => db.Interviews.Where(i => i.Id == id).ExecuteUpdateAsync(s => s.SetProperty(i => i.CreatedByUserId, fx.AdminId)));

            var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => SaveAsync(id, Payload(key, submit: true), token)));

            Assert.Single(results, r => r.Status == HttpStatusCode.OK);
            Assert.Equal(3, results.Count(r => r.Status == HttpStatusCode.Conflict));
            await AssertToldOnceAsync(candidateId, submissions: 1);
        }
    }

    [Fact]
    public async Task Two_panelists_submitting_at_once_complete_the_round_once()
    {
        var (secondEmail, secondId) = await fx.NewActiveUserAsync(Roles.Interviewer);
        var tokens = new[] { await fx.LoginAsync(fx.InterviewerEmail), await fx.LoginAsync(secondEmail) };
        for (var round = 0; round < Rounds; round++)
        {
            var (key, candidateId, id) = await NewInterviewAsync(fx.InterviewerId, secondId);
            await fx.WithDbAsync(db => db.Interviews.Where(i => i.Id == id).ExecuteUpdateAsync(s => s.SetProperty(i => i.CreatedByUserId, fx.AdminId)));

            var results = await Task.WhenAll(tokens.Select(t => SaveAsync(id, Payload(key, submit: true), t)));

            Assert.All(results, r => Assert.Equal(HttpStatusCode.OK, r.Status));
            await AssertToldOnceAsync(candidateId, submissions: 2);
        }
    }

    private Task AssertToldOnceAsync(int candidateId, int submissions) => fx.WithDbAsync(async db =>
    {
        var titles = await db.Notifications
            .Where(n => n.UserId == fx.AdminId && n.LinkUrl == $"/candidates/{candidateId}/evaluations")
            .Select(n => n.Title).ToListAsync();
        Assert.Equal(submissions, titles.Count(t => t == "Evaluation submitted"));
        Assert.Equal(1, titles.Count(t => t == "All evaluations in"));
    });
}
