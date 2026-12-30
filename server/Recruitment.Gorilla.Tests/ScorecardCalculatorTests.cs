using Recruitment.Gorilla.API.Models.Scoring;
using Recruitment.Gorilla.API.Services.Scoring;

namespace Recruitment.Gorilla.Tests;

/// <summary>The scoring rules of the weighted scorecard (#165). No database.</summary>
public class ScorecardCalculatorTests
{
    private static readonly SnapshotBand[] Bands =
    [
        new("Strong Hire", 80, false), new("Hire", 70, false), new("Lean Hire", 60, true), new("Lean No Hire", 50, false), new("No Hire", 0, false),
    ];

    /// <summary>A domain with its ratings; -1 is a criterion left unrated.</summary>
    private sealed record D(string Name, decimal Weight, int[] Ratings, decimal? Gate = null);

    private static ScorecardResult Score(params D[] domains) => Score(Bands, domains);

    private static ScorecardResult Score(SnapshotBand[] bands, params D[] domains)
    {
        var ratings = domains.SelectMany(d => d.Ratings.Select((r, i) => KeyValuePair.Create($"{d.Name}{i}", r < 0 ? null : (int?)r)));
        return ScorecardCalculator.Calculate(Rubric(bands, domains), ratings);
    }

    private static ScorecardSnapshot Rubric(SnapshotBand[] bands, params D[] domains) => new(1, 1, "R", 3.0m, 3.75m,
        domains.Select(d => new SnapshotDomain(d.Name, d.Weight, d.Gate, null,
            d.Ratings.Select((_, i) => new SnapshotCriterion($"{d.Name}{i}", $"{d.Name} {i}")).ToList())).ToList(), bands);

    /// <summary>One domain whose score is exactly <paramref name="percent"/>: 2000 ratings give steps of 0.01.</summary>
    private static D Exactly(decimal percent, decimal? gate = null)
    {
        const int n = 2000;
        var points = (int)(percent / 100m * 5m * n);
        return new D("A", 100, Enumerable.Range(0, n).Select(i => points / n + (i < points % n ? 1 : 0)).ToArray(), gate);
    }

    private static readonly D[] Mockup =
    [
        new("Communication & Thinking Quality", 20, [5, 4, 4, 4, 4, 4, 4], Gate: 3.0m),
        new("LLM / GenAI Fundamentals", 5, [4, 4, 4, 4]),
        new("Production AI & Agentic Systems", 20, [4, 4, 4, 4, 4, 4, 3, -1], Gate: 3.0m),
        new("AI-Assisted Development Practice", 20, [4, 4, 4, 4, 4, 3, 3], Gate: 3.0m),
        new("Backend, Data & Cloud Engineering", 10, [3, 3, 2, 2]),
        new("Security & Reliability", 10, [3, 3, 3, -1]),
        new("Delivery, Ownership & Collaboration", 10, [4, 3, 3, 3, 3]),
        new("Problem Solving (live scenario)", 5, [4, 3, 3]),
    ];

    [Fact]
    public void The_mockup_is_reproduced_exactly()
    {
        var result = Score(Mockup);

        Assert.Equal(71.6m, result.Score);
        Assert.Equal("Hire", result.Band);
        Assert.Null(result.BandBeforeGates);
        Assert.True(result.GatesPassed);
        Assert.Equal((100m, 100m), (result.AssessedWeight, result.TotalWeight));
        Assert.Equal([4.14m, 4.00m, 3.86m, 3.71m, 2.50m, 3.00m, 3.20m, 3.33m], result.Domains.Select(d => Math.Round(d.Average!.Value, 2)));
        Assert.Equal([16.6m, 4.0m, 15.4m, 14.9m, 5.0m, 6.0m, 6.4m, 3.3m], result.Domains.Select(d => Math.Round(d.Contribution!.Value, 1)));
        Assert.Equal(["7/7", "4/4", "7/8", "7/7", "4/4", "3/4", "5/5", "3/3"], result.Domains.Select(d => $"{d.RatedCount}/{d.CriteriaCount}"));
        Assert.Equal(
            [DomainStatus.Strong, DomainStatus.Strong, DomainStatus.Strong, DomainStatus.MeetsBar, DomainStatus.BelowBar, DomainStatus.MeetsBar, DomainStatus.MeetsBar, DomainStatus.MeetsBar],
            result.Domains.Select(d => d.Status!.Value));
    }

    [Theory]
    [InlineData(100, 100.0, "Strong Hire")]
    [InlineData(80, 80.0, "Strong Hire")]
    [InlineData(79.95, 80.0, "Strong Hire")] // shows 80.0, so it must read as 80.0
    [InlineData(79.94, 79.9, "Hire")]
    [InlineData(70, 70.0, "Hire")]
    [InlineData(69.96, 70.0, "Hire")]
    [InlineData(69.94, 69.9, "Lean Hire")]
    [InlineData(60, 60.0, "Lean Hire")]
    [InlineData(59.94, 59.9, "Lean No Hire")]
    [InlineData(50, 50.0, "Lean No Hire")]
    [InlineData(49.94, 49.9, "No Hire")]
    [InlineData(20, 20.0, "No Hire")]
    [InlineData(71.45, 71.5, "Hire")] // halves go up
    [InlineData(71.44, 71.4, "Hire")]
    public void The_band_follows_the_score_as_displayed(double percent, double shown, string band)
    {
        var result = Score(Exactly((decimal)percent));
        Assert.Equal((decimal)shown, result.Score);
        Assert.Equal(band, result.Band);
    }

    [Theory]
    [InlineData(90, "Lean Hire", "Strong Hire")]
    [InlineData(72, "Lean Hire", "Hire")]
    [InlineData(65, "Lean Hire", null)]
    [InlineData(55, "Lean No Hire", null)] // a cap is a ceiling: it never raises a band
    [InlineData(40, "No Hire", null)]
    public void A_failed_gate_caps_the_band_and_leaves_the_score(int percent, string band, string? before)
    {
        var result = Score(Exactly(percent, gate: 4.9m));
        Assert.Equal(percent, result.Score);
        Assert.Equal(band, result.Band);
        Assert.Equal(before, result.BandBeforeGates);
        Assert.False(result.GatesPassed);
    }

    [Fact]
    public void A_gate_passes_at_its_threshold_and_one_failure_among_several_is_enough()
    {
        Assert.True(Score(new D("A", 100, [3, 3], Gate: 3.0m)).GatesPassed);
        var result = Score(new D("A", 90, [5, 5], Gate: 3.0m), new D("B", 10, [2, 3], Gate: 3.0m));
        Assert.False(result.GatesPassed);
        Assert.Equal([true, false], result.Domains.Select(d => d.GatePassed!.Value));
        Assert.Equal("Lean Hire", result.Band);
    }

    [Fact]
    public void A_gate_on_an_unassessed_domain_is_unknown_and_caps_nothing()
    {
        var result = Score(new D("A", 50, [5, 5]), new D("B", 50, [-1, -1], Gate: 3.0m));
        Assert.Null(result.Domains[1].GatePassed);
        Assert.Null(result.GatesPassed);
        Assert.Equal("Strong Hire", result.Band);
    }

    [Fact]
    public void An_unassessed_domain_leaves_both_sides_of_the_division()
    {
        var result = Score(new D("A", 30, [4, 4]), new D("B", 70, [-1]));
        Assert.Equal(80.0m, result.Score);
        Assert.Equal((30m, 100m), (result.AssessedWeight, result.TotalWeight));
        Assert.Null(result.Domains[1].Average);
        Assert.Null(result.Domains[1].Status);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(0.97)]
    [InlineData(3)]
    public void Only_the_proportions_of_the_weights_matter(double scale)
    {
        var scaled = Mockup.Select(d => d with { Weight = d.Weight * (decimal)scale }).ToArray();
        Assert.Equal(71.6m, Score(scaled).Score);
    }

    [Fact]
    public void Nothing_to_score_gives_no_score_and_no_band()
    {
        foreach (var result in new[] { Score(new D("A", 100, [-1, -1])), Score(new D("A", 0, [5, 5])), Score() })
        {
            Assert.Null(result.Score);
            Assert.Null(result.Band);
        }
    }

    [Fact]
    public void A_zero_weight_domain_is_shown_but_does_not_count()
    {
        var result = Score(new D("A", 100, [4]), new D("B", 0, [1]));
        Assert.Equal(80.0m, result.Score);
        Assert.Equal(1m, result.Domains[1].Average);
    }

    [Fact]
    public void Unknown_keys_are_ignored_and_a_repeated_key_counts_once()
    {
        var rubric = Rubric(Bands, new D("A", 100, [0, 0]));
        var result = ScorecardCalculator.Calculate(rubric,
            [new("A0", 4), new("A0", 1), new("A1", 4), new("Removed", 1), new("a0", 1)]);
        Assert.Equal(80.0m, result.Score);
        Assert.Equal(2, result.Domains[0].RatedCount);
    }

    [Theory]
    [InlineData(new[] { 3, 3 }, DomainStatus.MeetsBar)]
    [InlineData(new[] { 3, 3, 3, 2 }, DomainStatus.BelowBar)]
    [InlineData(new[] { 4, 4, 4, 3 }, DomainStatus.Strong)] // exactly 3.75
    [InlineData(new[] { 4, 4, 3 }, DomainStatus.MeetsBar)]
    public void Domain_status_uses_the_rubrics_own_thresholds(int[] ratings, DomainStatus expected) =>
        Assert.Equal(expected, Score(new D("A", 100, ratings)).Domains[0].Status);

    [Fact]
    public void Bands_come_from_the_rubric_not_from_the_code()
    {
        var bands = new SnapshotBand[] { new("Go", 90, false), new("Stop", 10, false) };
        Assert.Equal("Stop", Score(bands, Exactly(80, gate: 5m)).Band); // no band is marked as the cap
        Assert.Equal("Stop", Score([new("Go", 90, false), new("Stop", 85, false)], Exactly(80)).Band); // under every band
    }

    /// <summary>
    /// A stored v1 snapshot, byte for byte. If this fails, scorecards submitted in the past stop loading: add a version or
    /// an optional member instead of changing what is here.
    /// </summary>
    [Fact]
    public void A_version_1_snapshot_still_loads()
    {
        const string stored = """{"version":1,"rubricId":7,"rubricName":"Backend","hiringBar":3.0,"strongThreshold":3.75,"domains":[{"name":"Tech","weight":60,"gateMinAverage":3.0,"gateLabel":"Must code","criteria":[{"key":"K1","label":"Design"}]},{"name":"People","weight":40,"gateMinAverage":null,"gateLabel":null,"criteria":[{"key":"K2","label":"Talks"}]}],"bands":[{"label":"Hire","minScore":70,"isGateFailureCap":false},{"label":"Lean Hire","minScore":60,"isGateFailureCap":true}]}""";
        var snapshot = ScorecardSnapshot.FromJson(stored)!;

        var result = ScorecardCalculator.Calculate(snapshot, [new("K1", 5), new("K2", 4)]);
        Assert.Equal((92.0m, "Hire"), (result.Score, result.Band));
        Assert.Equal("Must code", result.Domains[0].GateLabel);
        Assert.Equal(stored, snapshot.ToJson());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{"version":99,"domains":[],"bands":[]}""")]
    public void A_snapshot_that_cannot_be_read_is_none(string? json) => Assert.Null(ScorecardSnapshot.FromJson(json));
}
