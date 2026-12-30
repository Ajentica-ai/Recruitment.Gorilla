using Recruitment.Gorilla.API.Models.Scoring;

namespace Recruitment.Gorilla.API.Services.Scoring;

public enum DomainStatus { BelowBar, MeetsBar, Strong }

/// <summary>One domain's result. The numbers are null when nothing in the domain was rated.</summary>
public sealed record DomainScore(
    string Name, decimal Weight, int RatedCount, int CriteriaCount, decimal? Average, decimal? Contribution,
    DomainStatus? Status, decimal? GateMinAverage, string? GateLabel, bool? GatePassed);

/// <param name="Score">0 to 100 with one decimal, as shown. Null when nothing that carries weight was rated.</param>
/// <param name="BandBeforeGates">The band the score alone would give, when a failed gate lowered it. Otherwise null.</param>
/// <param name="GatesPassed">Null when there is no gate on an assessed domain.</param>
public sealed record ScorecardResult(
    decimal? Score, string? Band, string? BandBeforeGates, bool? GatesPassed,
    decimal AssessedWeight, decimal TotalWeight, IReadOnlyList<DomainScore> Domains);

/// <summary>
/// The scoring rules for the weighted scorecard (#165), and the only place they are written. Pure: no database, no clock.
/// <code>
/// average      = mean of the domain's rated criteria, 1 to 5
/// contribution = average / 5 * weight
/// score        = sum of contributions / sum of weights * 100, over assessed domains only
/// </code>
/// Nothing is rounded until the end, because rounding each domain first adds up to a visible error. The band is chosen
/// from the ROUNDED score, so the number and the label on screen can never disagree: 69.96 shows as 70.0 and must not
/// read "Lean Hire". A failed gate lowers the band to the cap at most and never changes the score.
/// </summary>
public static class ScorecardCalculator
{
    private const decimal MaxRating = 5m;

    public static ScorecardResult Calculate(ScorecardSnapshot rubric, IEnumerable<KeyValuePair<string, int?>> ratings)
    {
        // Ratings on keys the rubric does not have are ignored. If a key somehow appears twice, the first one counts.
        var byKey = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (key, rating) in ratings)
            if (rating is int value) byKey.TryAdd(key, value);

        var domains = rubric.Domains.Select(d => ScoreDomain(d, byKey, rubric)).ToList();
        var assessed = domains.Where(d => d.Average is not null).ToList();
        var assessedWeight = assessed.Sum(d => d.Weight);
        var totalWeight = domains.Sum(d => d.Weight);

        decimal? score = assessedWeight > 0
            ? Round(assessed.Sum(d => d.Contribution!.Value) / assessedWeight * 100m)
            : null;

        var gates = assessed.Where(d => d.GatePassed is not null).ToList();
        bool? gatesPassed = gates.Count == 0 ? null : gates.All(d => d.GatePassed == true);

        var band = score is decimal s ? BandFor(rubric.Bands, s) : null;
        var cap = rubric.Bands.FirstOrDefault(b => b.IsGateFailureCap);
        var capped = band is not null && cap is not null && gatesPassed == false && band.MinScore > cap.MinScore;

        return new ScorecardResult(
            score, capped ? cap!.Label : band?.Label, capped ? band!.Label : null, gatesPassed, assessedWeight, totalWeight, domains);
    }

    private static DomainScore ScoreDomain(SnapshotDomain domain, Dictionary<string, int> ratings, ScorecardSnapshot rubric)
    {
        var rated = domain.Criteria.Select(c => c.Key).Distinct()
            .Where(ratings.ContainsKey).Select(k => (decimal)ratings[k]).ToList();
        if (rated.Count == 0)
            return new DomainScore(domain.Name, domain.Weight, 0, domain.Criteria.Count, null, null, null,
                domain.GateMinAverage, domain.GateLabel, null);

        var average = rated.Sum() / rated.Count;
        var status = average < rubric.HiringBar ? DomainStatus.BelowBar
            : average >= rubric.StrongThreshold ? DomainStatus.Strong
            : DomainStatus.MeetsBar;
        return new DomainScore(domain.Name, domain.Weight, rated.Count, domain.Criteria.Count,
            average, average / MaxRating * domain.Weight, status,
            domain.GateMinAverage, domain.GateLabel, domain.GateMinAverage is decimal gate ? average >= gate : null);
    }

    /// <summary>
    /// One decimal, halves up. The first rounding removes the last-digit noise a repeating division leaves, which would
    /// otherwise turn an exact 71.45 into 71.4499... and round it down.
    /// </summary>
    private static decimal Round(decimal value) =>
        Math.Round(Math.Round(value, 12), 1, MidpointRounding.AwayFromZero);

    /// <summary>The highest band the score reaches. A score under every band gets the lowest one.</summary>
    private static SnapshotBand? BandFor(IReadOnlyList<SnapshotBand> bands, decimal score) =>
        bands.Where(b => score >= b.MinScore).MaxBy(b => b.MinScore) ?? bands.MinBy(b => b.MinScore);
}
