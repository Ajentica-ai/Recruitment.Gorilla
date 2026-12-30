using Microsoft.EntityFrameworkCore;
using Recruitment.Gorilla.API.Auth;
using Recruitment.Gorilla.API.DTOs;
using Recruitment.Gorilla.API.Models;
using Recruitment.Gorilla.API.Services;
using Recruitment.Gorilla.Tests.Infrastructure;

namespace Recruitment.Gorilla.Tests;

/// <summary>Weighted rubrics and the scorecards made from them (#165).</summary>
public class ScorecardServiceTests(MySqlDatabaseFixture fixture) : DbTestBase(fixture)
{
    private static UpsertEvaluationRubricDto Weighted(string? name = null) => new(
        name ?? $"Weighted {Guid.NewGuid():N}", null, false, true, 3.0m, 3.75m,
        [
            Rubrics.Domain("Tech", 60, ("Design", "System design"), ("Code", "Coding")) with { GateMinAverage = 3.0m, GateLabel = "Must code" },
            Rubrics.Domain("People", 40, ("Talk", "Communication")),
        ]);

    private async Task<EvaluationRubricDto> CreateAsync(UpsertEvaluationRubricDto dto)
    {
        var (rubric, error, _) = await EvaluationRubrics().CreateAsync(dto, 0);
        Assert.Null(error);
        return rubric!;
    }

    private async Task<EvaluationRubricDto> UpdateAsync(int id, UpsertEvaluationRubricDto dto)
    {
        var (rubric, error, _, _) = await EvaluationRubrics().UpdateAsync(id, dto, 0);
        Assert.Null(error);
        Db.ChangeTracker.Clear();
        return rubric!;
    }

    private (Interview Interview, User Interviewer, User Recruiter) Book(int rubricId, params User[] morePanel)
    {
        var recruiter = Data.AddUser(Roles.Recruiter);
        var role = Data.AddRole($"Role-{Guid.NewGuid():N}");
        role.EvaluationRubricId = rubricId;
        Db.SaveChanges();
        var interviewer = Data.AddUser(Roles.Interviewer);
        var interview = Data.AddInterview(Data.AddCandidate(ownerUserId: recruiter.Id, roleId: role.Id).Id, interviewer.Id);
        foreach (var user in morePanel) Db.InterviewInterviewers.Add(new InterviewInterviewer { InterviewId = interview.Id, UserId = user.Id });
        Db.SaveChanges();
        return (interview, interviewer, recruiter);
    }

    private static List<EvaluationItemDto> Ratings(int design, int code, int talk) =>
        [new("Design", design, null), new("Code", code, null), new("Talk", talk, null)];

    private async Task<InterviewEvaluationDto> SubmitAsync(int interviewId, int userId, List<EvaluationItemDto> items, bool submit = true)
    {
        var (dto, error, _, _) = await Interviews().UpsertEvaluationAsync(interviewId, userId, new UpsertEvaluationDto(
            "Summary", "Recommended", null, 4, items, submit, Strengths: " Clear \n\n Fast ", RedFlags: "  "));
        Assert.Null(error);
        Db.ChangeTracker.Clear();
        return dto!;
    }

    // ----- Snapshot -----

    [Fact]
    public async Task Editing_or_deleting_the_rubric_never_changes_a_submitted_scorecard()
    {
        var rubric = await CreateAsync(Weighted());
        var (interview, interviewer, _) = Book(rubric.Id);
        await SubmitAsync(interview.Id, interviewer.Id, Ratings(5, 4, 3));

        var before = (await Interviews().GetOwnScorecardAsync(interview.Id, interviewer.Id))!;
        Assert.Equal(78.0m, before.Result!.Score); // 4.5/5*60 + 3/5*40
        Assert.Equal("Hire", before.Result.Band);

        // Rename a domain, move all the weight, raise the bar and drop a criterion.
        var edited = Rubrics.From(rubric);
        await UpdateAsync(rubric.Id, edited with
        {
            HiringBar = 4, StrongThreshold = 5,
            Domains = [edited.Domains[0] with { Name = "Renamed", Weight = 5, GateMinAverage = 5, Criteria = [edited.Domains[0].Criteria[0]] }, edited.Domains[1] with { Weight = 95 }],
        });
        Assert.Equivalent(before, await Interviews().GetOwnScorecardAsync(interview.Id, interviewer.Id), strict: true);

        await EvaluationRubrics().DeleteAsync(rubric.Id, 0);
        Db.ChangeTracker.Clear();
        Assert.Equivalent(before, await Interviews().GetOwnScorecardAsync(interview.Id, interviewer.Id), strict: true);
    }

    [Fact]
    public async Task Submitting_stores_the_result_and_a_draft_stores_none()
    {
        var rubric = await CreateAsync(Weighted());
        var (interview, interviewer, _) = Book(rubric.Id);

        await SubmitAsync(interview.Id, interviewer.Id, Ratings(2, 2, 5), submit: false);
        var draft = await Db.InterviewEvaluations.AsNoTracking().SingleAsync(e => e.InterviewId == interview.Id);
        Assert.Null(draft.ScorecardSnapshotJson);
        Assert.Null(draft.ComputedScore);
        Assert.Null(await Interviews().GetOwnScorecardAsync(interview.Id, interviewer.Id));

        var dto = await SubmitAsync(interview.Id, interviewer.Id, Ratings(4, 1, 5));
        var stored = await Db.InterviewEvaluations.AsNoTracking().SingleAsync(e => e.InterviewId == interview.Id);
        Assert.Equal((70.0m, "Lean Hire", false), (stored.ComputedScore, stored.ComputedBand, stored.GatesPassed)); // 2.5 fails the gate
        Assert.Equal((1, rubric.Id), (stored.SnapshotVersion, stored.EvaluationRubricId));
        Assert.Equal((70.0m, "Lean Hire"), (dto.Score, dto.Band));
        Assert.Equal("Clear\nFast", dto.Strengths);
        Assert.Null(dto.RedFlags);
        Assert.Equal("Hire", (await Interviews().GetOwnScorecardAsync(interview.Id, interviewer.Id))!.Result!.BandBeforeGates);
    }

    [Fact]
    public async Task An_evaluation_from_before_weighted_scoring_keeps_its_ratings_and_gets_no_score()
    {
        var rubric = await CreateAsync(Weighted());
        var (interview, interviewer, _) = Book(rubric.Id);
        Data.AddSubmittedEvaluation(interview.Id, interviewer.Id);
        Db.ChangeTracker.Clear();

        var card = (await Interviews().GetOwnScorecardAsync(interview.Id, interviewer.Id))!;
        Assert.True(card.IsLegacy);
        Assert.Null(card.Result);
        Assert.NotEmpty(card.Evaluation.Items);
        Assert.NotNull(card.Evaluation.OverallRating);
    }

    [Fact]
    public async Task Without_any_rubric_saving_says_what_to_do_instead_of_using_hidden_criteria()
    {
        var (interview, interviewer, _) = Book((await CreateAsync(Weighted())).Id);
        await Db.EvaluationRubrics.ExecuteUpdateAsync(s => s.SetProperty(r => r.IsActive, false));
        Db.ChangeTracker.Clear();

        var (dto, error, _, _) = await Interviews().UpsertEvaluationAsync(interview.Id, interviewer.Id,
            new UpsertEvaluationDto(null, null, null, null, [new("RelevanceOfExperience", 4, null)], false));
        Assert.Null(dto);
        Assert.Equal(InterviewService.NoRubricError, error);
    }

    // ----- Who sees what -----

    [Fact]
    public async Task Scorecards_follow_the_access_rules_of_the_evaluations()
    {
        var peer = Data.AddUser(Roles.Interviewer);
        var panelRecruiter = Data.AddUser(Roles.Recruiter);
        var (interview, first, recruiter) = Book((await CreateAsync(Weighted())).Id, peer, panelRecruiter);
        await SubmitAsync(interview.Id, first.Id, Ratings(5, 5, 5));
        await SubmitAsync(interview.Id, peer.Id, Ratings(4, 4, 4), submit: false);

        async Task<int?> Count(User user, bool admin = false, bool recruiterRole = false) =>
            (await Interviews().GetScorecardsAsync(interview.Id, user.Id, admin, recruiterRole))?.Count;

        var admin = Data.AddUser(Roles.Admin);
        var stranger = Data.AddUser(Roles.Recruiter);
        Assert.Equal(1, await Count(admin, admin: true)); // never a draft
        Assert.Equal(1, await Count(recruiter, recruiterRole: true));
        Assert.Null(await Count(stranger, recruiterRole: true));
        Assert.Null(await Count(peer)); // has not submitted yet, so nothing of a colleague's
        await Db.Candidates.Where(c => c.Id == interview.CandidateId).ExecuteUpdateAsync(s => s.SetProperty(c => c.OwnerUserId, panelRecruiter.Id));
        Assert.Null(await Count(panelRecruiter, recruiterRole: true)); // owning the candidate does not get round that

        await SubmitAsync(interview.Id, peer.Id, Ratings(4, 4, 4));
        Assert.Equal(2, await Count(peer));
        Assert.Equal(2, await Count(first));

        await Db.Interviews.Where(i => i.Id == interview.Id).ExecuteUpdateAsync(s => s.SetProperty(i => i.Status, InterviewStatuses.Cancelled));
        Assert.Null(await Count(admin, admin: true));
        Assert.Null(await Interviews().GetOwnScorecardAsync(interview.Id, first.Id));
    }

    [Fact]
    public async Task A_grantee_sees_scorecards_only_with_a_grant()
    {
        var (interview, interviewer, recruiter) = Book((await CreateAsync(Weighted())).Id);
        await SubmitAsync(interview.Id, interviewer.Id, Ratings(5, 5, 5));
        var grantee = Data.AddUser(Roles.Interviewer);
        Assert.Null(await Interviews().GetScorecardsAsync(interview.Id, grantee.Id, false, false));

        Db.EvaluationAccessGrants.Add(new EvaluationAccessGrant { CandidateId = interview.CandidateId, GranteeUserId = grantee.Id, GrantedByUserId = recruiter.Id });
        Db.SaveChanges();
        Assert.Single((await Interviews().GetScorecardsAsync(interview.Id, grantee.Id, false, false))!);
    }

    [Fact]
    public async Task A_preview_scores_partial_ratings_saves_nothing_and_is_for_the_panel_only()
    {
        var (interview, interviewer, recruiter) = Book((await CreateAsync(Weighted())).Id);
        var (score, error, _) = await Interviews().PreviewScorecardAsync(interview.Id, interviewer.Id, [new("Design", 4, null), new("Talk", null, null)]);
        Assert.Null(error);
        Assert.Equal((80.0m, 60m, 100m), (score!.Score, score.AssessedWeight, score.TotalWeight));
        Assert.False(await Db.InterviewEvaluations.AnyAsync(e => e.InterviewId == interview.Id));

        Assert.True((await Interviews().PreviewScorecardAsync(interview.Id, recruiter.Id, [])).NotFound);
        Assert.NotNull((await Interviews().PreviewScorecardAsync(interview.Id, interviewer.Id, [new("Design", 9, null)])).Error);
    }

    // ----- Rubric editing -----

    [Fact]
    public async Task Saving_keeps_the_ids_of_what_stays_and_takes_the_new_order()
    {
        var rubric = await CreateAsync(Weighted());
        var ids = rubric.Criteria.ToDictionary(c => c.Key, c => c.Id);
        var dto = Rubrics.From(rubric);

        // Swap the domains, move "Code" to People, add one, drop none.
        var (tech, people) = (dto.Domains[0], dto.Domains[1]);
        var updated = await UpdateAsync(rubric.Id, dto with
        {
            Domains =
            [
                people with { Name = "People & teamwork", Criteria = [tech.Criteria[1], .. people.Criteria] },
                tech with { Criteria = [tech.Criteria[0], new(null, "Debug", "Debugging", null)] },
            ],
        });

        Assert.Equal(["Code", "Talk", "Design", "Debug"], updated.Criteria.Select(c => c.Key));
        Assert.All(updated.Criteria.Where(c => c.Key != "Debug"), c => Assert.Equal(ids[c.Key], c.Id));
        Assert.Equal([rubric.Domains[1].Id, rubric.Domains[0].Id], updated.Domains.Select(d => d.Id));
        Assert.Equal("People & teamwork", updated.Criteria[0].SectionName);
        Assert.Equal(5, updated.Bands.Count);

        // Without ids, names and keys identify the same rows.
        var again = Rubrics.From(updated);
        var noIds = await UpdateAsync(rubric.Id, again with
        {
            Domains = again.Domains.Select(d => d with { Id = null, Criteria = d.Criteria.Select(c => c with { Id = null }).ToList() }).ToList(),
        });
        Assert.Equal(updated.Criteria.Select(c => c.Id), noIds.Criteria.Select(c => c.Id));
        Assert.Equal(updated.Domains.Select(d => d.Id), noIds.Domains.Select(d => d.Id));

        // Dropping a domain drops its criteria.
        var one = Rubrics.From(noIds);
        var last = await UpdateAsync(rubric.Id, one with { Domains = [one.Domains[0] with { Weight = 100 }] });
        Assert.Equal(["Code", "Talk"], last.Criteria.Select(c => c.Key));
        Assert.Equal(2, await Db.RubricCriteria.CountAsync(c => c.EvaluationRubricId == rubric.Id));
    }

    [Fact]
    public async Task An_id_from_another_rubric_does_not_touch_that_rubric()
    {
        var victim = await CreateAsync(Weighted());
        var rubric = await CreateAsync(Weighted());
        var dto = Rubrics.From(rubric);
        await UpdateAsync(rubric.Id, dto with { Domains = [dto.Domains[0] with { Id = victim.Domains[0].Id, Name = "Taken" }, dto.Domains[1]] });
        Assert.Equal("Tech", (await EvaluationRubrics().GetByIdAsync(victim.Id))!.Domains[0].Name);
    }

    [Fact]
    public async Task A_copy_has_everything_that_affects_the_score()
    {
        var source = await CreateAsync(Weighted() with { HiringBar = 2.5m, StrongThreshold = 4.5m });
        var (copy, _, _) = await EvaluationRubrics().CloneAsync(source.Id, 0);
        Assert.Equal((2.5m, 4.5m), (copy!.HiringBar, copy.StrongThreshold));
        Assert.Equal(source.Domains.Select(d => (d.Name, d.Weight, d.GateMinAverage, d.GateLabel)), copy.Domains.Select(d => (d.Name, d.Weight, d.GateMinAverage, d.GateLabel)));
        Assert.Equal(source.Criteria.Select(c => (c.SectionName, c.Key)), copy.Criteria.Select(c => (c.SectionName, c.Key)));
        Assert.Equal(source.Bands, copy.Bands);
    }

    public static TheoryData<string, UpsertEvaluationRubricDto> Invalid()
    {
        var ok = Weighted("Invalid");
        UpsertEvaluationRubricDto First(Func<UpsertRubricDomainDto, UpsertRubricDomainDto> change) =>
            ok with { Domains = [change(ok.Domains[0]), ok.Domains[1]] };
        return new()
        {
            { "They total 95.", First(d => d with { Weight = 55 }) },
            { "They total 100.6.", First(d => d with { Weight = 60.6m }) },
            { "At least one domain", ok with { Domains = [] } },
            { "at least one criterion", First(d => d with { Criteria = [] }) },
            { "must have a name", First(d => d with { Name = " " }) },
            { "own name", First(d => d with { Name = "people" }) },
            { "Duplicate criterion key", First(d => d with { Criteria = [new(null, "talk", "x", null)] }) },
            { "longer than 60", First(d => d with { Criteria = [new(null, new string('k', 61), "x", null)] }) },
            { "cannot be below the hiring bar", ok with { HiringBar = 4, StrongThreshold = 3.5m } },
            { "between 1 and 5", ok with { HiringBar = 0 } },
            { "gate of 'Tech'", First(d => d with { GateMinAverage = 6 }) },
            { "between 0 and 100", First(d => d with { Weight = -1 }) },
        };
    }

    [Theory]
    [MemberData(nameof(Invalid))]
    public async Task Invalid_rubrics_are_refused_with_the_reason(string reason, UpsertEvaluationRubricDto dto)
    {
        var (rubric, error, _) = await EvaluationRubrics().CreateAsync(dto, 0);
        Assert.Null(rubric);
        Assert.Contains(reason, error);
    }

    [Theory]
    [InlineData(33.3)]
    [InlineData(33.5)]
    public async Task Weights_may_be_half_a_point_off_100(double each)
    {
        var dto = Weighted() with { Domains = [Rubrics.Domain("A", (decimal)each, ("a", "a")), Rubrics.Domain("B", (decimal)each, ("b", "b")), Rubrics.Domain("C", (decimal)each, ("c", "c"))] };
        Assert.Equal(3, (await CreateAsync(dto)).Domains.Count);
    }
}
