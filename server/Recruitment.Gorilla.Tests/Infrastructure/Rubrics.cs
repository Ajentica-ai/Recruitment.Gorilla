using Recruitment.Gorilla.API.DTOs;

namespace Recruitment.Gorilla.Tests.Infrastructure;

/// <summary>Builds rubric payloads from a flat list of criteria, giving each named domain an even share of the weight.</summary>
public static class Rubrics
{
    public static UpsertEvaluationRubricDto Upsert(
        string name, string? description, bool isDefault, bool isActive, params (string Domain, string Key, string Label)[] criteria)
    {
        var groups = criteria.GroupBy(c => c.Domain).ToList();
        return new UpsertEvaluationRubricDto(name, description, isDefault, isActive, 3.0m, 3.75m,
            groups.Select(g => Domain(g.Key, 100m / groups.Count, g.Select(c => (c.Key, c.Label)).ToArray())).ToList());
    }

    public static UpsertRubricDomainDto Domain(string name, decimal weight, params (string Key, string Label)[] criteria) =>
        new(null, name, weight, null, null, criteria.Select(c => new UpsertRubricCriterionDto(null, c.Key, c.Label, null)).ToList());

    /// <summary>The payload the editor would send back for an unchanged rubric.</summary>
    public static UpsertEvaluationRubricDto From(EvaluationRubricDto r) => new(
        r.Name, r.Description, r.IsDefault, r.IsActive, r.HiringBar, r.StrongThreshold,
        r.Domains.Select(d => new UpsertRubricDomainDto(d.Id, d.Name, d.Weight, d.GateMinAverage, d.GateLabel,
            d.CriterionIds.Select(id => r.Criteria.Single(c => c.Id == id))
                .Select(c => new UpsertRubricCriterionDto(c.Id, c.Key, c.Label, c.Hint)).ToList())).ToList());
}
