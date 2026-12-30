using Microsoft.EntityFrameworkCore;
using Recruitment.Gorilla.API.Data;
using Recruitment.Gorilla.API.DTOs;
using Recruitment.Gorilla.API.Models;
using Recruitment.Gorilla.API.Models.Scoring;

namespace Recruitment.Gorilla.API.Services;

public class EvaluationRubricService(AppDbContext db, AuditService audit)
{
    public async Task<List<EvaluationRubricDto>> GetAllAsync()
    {
        var rubrics = await db.EvaluationRubrics
            .Include(r => r.Criteria)
            .Include(r => r.Domains)
            .Include(r => r.Bands)
            .Include(r => r.RoleAppliedOptions)
            .OrderByDescending(r => r.IsDefault)
            .ThenBy(r => r.Name)
            .ToListAsync();

        return rubrics.Select(ToDto).ToList();
    }

    public async Task<EvaluationRubricDto?> GetByIdAsync(int id)
    {
        var rubric = await db.EvaluationRubrics
            .Include(r => r.Criteria)
            .Include(r => r.Domains)
            .Include(r => r.Bands)
            .Include(r => r.RoleAppliedOptions)
            .FirstOrDefaultAsync(r => r.Id == id);

        return rubric is null ? null : ToDto(rubric);
    }

    /// <summary>
    /// The rubric an interview is scored against, as a DTO: see <see cref="ResolveAsync"/>. Null when the
    /// interview does not exist or no rubric exists at all.
    /// </summary>
    public async Task<EvaluationRubricDto?> GetForInterviewAsync(int interviewId)
    {
        var candidate = await db.Interviews
            .Where(i => i.Id == interviewId)
            .Select(i => new { i.Candidate.RoleAppliedOptionId, i.Candidate.AppliedRole })
            .FirstOrDefaultAsync();
        if (candidate is null) return null;

        var rubric = await ResolveAsync(db, candidate.RoleAppliedOptionId, candidate.AppliedRole);
        return rubric is null ? null : ToDto(rubric);
    }

    /// <summary>
    /// The single rule for which rubric a candidate's interviews use (#188), shared by the rubric endpoint
    /// and by evaluation validation so they cannot disagree. The candidate's job opening is found by
    /// <c>RoleAppliedOptionId</c>, which is what the UI sets. The legacy free-text <c>AppliedRole</c> is
    /// matched by opening name only when there is no link, so candidates from before the link existed keep
    /// working (and a rename of an opening cannot break a linked candidate). The opening's rubric counts
    /// only if it is active and has criteria; otherwise the default active rubric, then any active one.
    /// </summary>
    public static async Task<EvaluationRubric?> ResolveAsync(AppDbContext db, int? roleAppliedOptionId, string? legacyRoleName)
    {
        IQueryable<RoleAppliedOption> openings = db.RoleAppliedOptions
            .Include(r => r.EvaluationRubric).ThenInclude(er => er!.Criteria)
            .Include(r => r.EvaluationRubric).ThenInclude(er => er!.Domains)
            .Include(r => r.EvaluationRubric).ThenInclude(er => er!.Bands)
            .Include(r => r.EvaluationRubric).ThenInclude(er => er!.RoleAppliedOptions);

        RoleAppliedOption? opening = null;
        if (roleAppliedOptionId is int roleId)
            opening = await openings.FirstOrDefaultAsync(r => r.Id == roleId);
        else if (!string.IsNullOrWhiteSpace(legacyRoleName))
            opening = await openings.FirstOrDefaultAsync(r => r.Name == legacyRoleName);

        if (opening?.EvaluationRubric is { IsActive: true } own && own.Criteria.Count > 0)
            return own;

        // By id, so "any active one" is the same one on every call.
        return await db.EvaluationRubrics
            .Include(r => r.Criteria)
            .Include(r => r.Domains)
            .Include(r => r.Bands)
            .Include(r => r.RoleAppliedOptions)
            .Where(r => r.IsActive)
            .OrderByDescending(r => r.IsDefault).ThenBy(r => r.Id)
            .FirstOrDefaultAsync();
    }

    public async Task<(EvaluationRubricDto? Rubric, string? Error, bool Conflict)> CreateAsync(
        UpsertEvaluationRubricDto dto, int userId)
    {
        var name = dto.Name.Trim();
        if (string.IsNullOrWhiteSpace(name))
            return (null, "Rubric name is required.", false);

        if (await db.EvaluationRubrics.AnyAsync(r => r.Name == name))
            return (null, "A rubric with this name already exists.", true);

        if (ValidateStructure(dto) is string structureError)
            return (null, structureError, false);

        if (dto.IsDefault)
        {
            var existingDefaults = await db.EvaluationRubrics.Where(r => r.IsDefault).ToListAsync();
            foreach (var d in existingDefaults) d.IsDefault = false;
        }

        var rubric = new EvaluationRubric
        {
            Name = name,
            Description = string.IsNullOrWhiteSpace(dto.Description) ? null : dto.Description.Trim(),
            IsDefault = dto.IsDefault,
            IsActive = dto.IsActive,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            Bands = RubricBand.Defaults(),
        };
        ApplyStructure(rubric, dto);

        db.EvaluationRubrics.Add(rubric);
        await db.SaveChangesAsync();

        await audit.RecordAsync("EvaluationRubric.Created", entityType: "EvaluationRubric", entityId: rubric.Id,
            summary: $"Created evaluation rubric scorecard '{rubric.Name}' with {rubric.Criteria.Count} criteria.");

        return (ToDto(rubric), null, false);
    }

    public async Task<(EvaluationRubricDto? Rubric, string? Error, bool NotFound, bool Conflict)> UpdateAsync(
        int id, UpsertEvaluationRubricDto dto, int userId)
    {
        var rubric = await db.EvaluationRubrics
            .Include(r => r.Criteria)
            .Include(r => r.Domains)
            .Include(r => r.Bands)
            .Include(r => r.RoleAppliedOptions)
            .FirstOrDefaultAsync(r => r.Id == id);

        if (rubric is null) return (null, null, true, false);

        var name = dto.Name.Trim();
        if (string.IsNullOrWhiteSpace(name))
            return (null, "Rubric name is required.", false, false);

        if (await db.EvaluationRubrics.AnyAsync(r => r.Id != id && r.Name == name))
            return (null, "A rubric with this name already exists.", false, true);

        if (ValidateStructure(dto) is string structureError)
            return (null, structureError, false, false);

        // The default rubric is what every candidate without an opening rubric is scored on, so it has to stay
        // the default and stay active; otherwise the page and the server stop resolving the same rubric and
        // every evaluation save fails (#191). Another rubric is made the default first.
        if (rubric.IsDefault && !dto.IsActive)
            return (null, "The default evaluation rubric cannot be deactivated. Designate another rubric as default first.", false, false);
        if (rubric.IsDefault && !dto.IsDefault)
            return (null, "The default evaluation rubric cannot stop being the default. Designate another rubric as default instead.", false, false);

        if (dto.IsDefault && !rubric.IsDefault)
        {
            var otherDefaults = await db.EvaluationRubrics.Where(r => r.Id != id && r.IsDefault).ToListAsync();
            foreach (var d in otherDefaults) d.IsDefault = false;
        }

        rubric.Name = name;
        rubric.Description = string.IsNullOrWhiteSpace(dto.Description) ? null : dto.Description.Trim();
        rubric.IsDefault = dto.IsDefault;
        rubric.IsActive = dto.IsActive;
        rubric.UpdatedAt = DateTime.UtcNow;

        ApplyStructure(rubric, dto);

        await db.SaveChangesAsync();

        await audit.RecordAsync("EvaluationRubric.Updated", entityType: "EvaluationRubric", entityId: rubric.Id,
            summary: $"Updated evaluation rubric scorecard '{rubric.Name}'.");

        return (ToDto(rubric), null, false, false);
    }

    public async Task<(bool Success, string? Error, bool NotFound)> DeleteAsync(int id, int userId)
    {
        var rubric = await db.EvaluationRubrics
            .Include(r => r.RoleAppliedOptions)
            .FirstOrDefaultAsync(r => r.Id == id);

        if (rubric is null) return (false, null, true);

        if (rubric.IsDefault)
            return (false, "The default evaluation rubric cannot be deleted. Designate another rubric as default first.", false);

        var name = rubric.Name;
        db.EvaluationRubrics.Remove(rubric);
        await db.SaveChangesAsync();

        await audit.RecordAsync("EvaluationRubric.Deleted", entityType: "EvaluationRubric", entityId: id,
            summary: $"Deleted evaluation rubric scorecard '{name}'.");

        return (true, null, false);
    }

    public async Task<(EvaluationRubricDto? Rubric, string? Error, bool NotFound)> CloneAsync(int id, int userId)
    {
        var source = await db.EvaluationRubrics
            .Include(r => r.Criteria)
            .Include(r => r.Domains)
            .Include(r => r.Bands)
            .FirstOrDefaultAsync(r => r.Id == id);

        if (source is null) return (null, null, true);

        var baseName = $"{source.Name} (Copy)";
        var name = baseName;
        var counter = 1;
        while (await db.EvaluationRubrics.AnyAsync(r => r.Name == name))
        {
            counter++;
            name = $"{source.Name} (Copy {counter})";
        }

        var clone = new EvaluationRubric
        {
            Name = name,
            Description = source.Description,
            IsDefault = false,
            IsActive = true,
            HiringBar = source.HiringBar,
            StrongThreshold = source.StrongThreshold,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            Bands = source.Bands.Select(b => new RubricBand
            {
                Label = b.Label, MinScore = b.MinScore, SortOrder = b.SortOrder, IsGateFailureCap = b.IsGateFailureCap,
            }).ToList(),
        };
        foreach (var domain in source.Domains.OrderBy(d => d.SortOrder))
        {
            var copy = new RubricDomain
            {
                Name = domain.Name, Weight = domain.Weight, SortOrder = domain.SortOrder,
                GateMinAverage = domain.GateMinAverage, GateLabel = domain.GateLabel,
            };
            clone.Domains.Add(copy);
            foreach (var c in domain.Criteria.OrderBy(c => c.SortOrder))
                clone.Criteria.Add(new RubricCriterion { Domain = copy, Key = c.Key, Label = c.Label, Hint = c.Hint, SortOrder = c.SortOrder });
        }

        db.EvaluationRubrics.Add(clone);
        await db.SaveChangesAsync();

        await audit.RecordAsync("EvaluationRubric.Created", entityType: "EvaluationRubric", entityId: clone.Id,
            summary: $"Cloned evaluation rubric scorecard from '{source.Name}' to '{clone.Name}'.");

        return (ToDto(clone), null, false);
    }

    public async Task<(bool Success, string? Error, bool NotFound)> SetDefaultAsync(int id, int userId)
    {
        var rubric = await db.EvaluationRubrics.FirstOrDefaultAsync(r => r.Id == id);
        if (rubric is null) return (false, null, true);

        var all = await db.EvaluationRubrics.ToListAsync();
        foreach (var r in all)
        {
            r.IsDefault = (r.Id == id);
            if (r.Id == id) r.IsActive = true;
        }

        await db.SaveChangesAsync();

        await audit.RecordAsync("EvaluationRubric.Updated", entityType: "EvaluationRubric", entityId: id,
            summary: $"Set evaluation rubric '{rubric.Name}' as system default.");

        return (true, null, false);
    }

    /// <summary>How far the weights may be from 100. Three equal domains cannot total exactly 100 with one decimal.</summary>
    private const decimal WeightTolerance = 0.5m;

    private static string? ValidateStructure(UpsertEvaluationRubricDto dto)
    {
        if (dto.HiringBar is < 1 or > 5 || dto.StrongThreshold is < 1 or > 5)
            return "The hiring bar and the strong threshold must be between 1 and 5.";
        if (dto.StrongThreshold < dto.HiringBar)
            return "The strong threshold cannot be below the hiring bar.";
        if (dto.Domains is null || dto.Domains.Count == 0)
            return "At least one domain is required.";

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in dto.Domains)
        {
            var name = d.Name?.Trim();
            if (string.IsNullOrEmpty(name)) return "All domains must have a name.";
            if (name.Length > 150) return "A domain name cannot exceed 150 characters.";
            if (!names.Add(name)) return $"Two domains are named '{name}'. Each domain needs its own name.";
            if (d.Weight is < 0 or > 100) return $"The weight of '{name}' must be between 0 and 100.";
            if (d.GateMinAverage is < 1 or > 5) return $"The gate of '{name}' must be between 1 and 5.";
            if (d.GateLabel?.Trim().Length > 100) return $"The gate label of '{name}' cannot exceed 100 characters.";
            if (d.Criteria is null || d.Criteria.Count == 0) return $"'{name}' must have at least one criterion.";

            foreach (var c in d.Criteria)
            {
                var key = c.Key?.Trim();
                if (string.IsNullOrEmpty(key)) return "All criteria must have a unique identifier key.";
                if (key.Length > 60) return $"The criterion key '{key}' is longer than 60 characters.";
                if (string.IsNullOrWhiteSpace(c.Label)) return "All criteria must have a descriptive label.";
                if (c.Label.Trim().Length > 200) return "A criterion label cannot exceed 200 characters.";
                if (c.Hint?.Trim().Length > 500) return "A criterion hint cannot exceed 500 characters.";
                if (!keys.Add(key)) return $"Duplicate criterion key '{key}'. Each criterion must have a unique key.";
            }
        }

        var total = dto.Domains.Sum(d => d.Weight);
        return Math.Abs(total - 100m) <= WeightTolerance
            ? null
            : $"Domain weights must total 100. They total {total.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)}.";
    }

    /// <summary>
    /// Brings the rubric's domains and criteria in line with <paramref name="dto"/>, changing rows in place. A domain is
    /// recognised by its id, else its name; a criterion by its id, else its key. This used to delete and recreate
    /// everything, so ids changed on every save (#165).
    /// </summary>
    private void ApplyStructure(EvaluationRubric rubric, UpsertEvaluationRubricDto dto)
    {
        rubric.HiringBar = dto.HiringBar;
        rubric.StrongThreshold = dto.StrongThreshold;

        var oldDomains = rubric.Domains.ToList();
        var oldCriteria = rubric.Criteria.ToList();

        // Everything with an id is claimed first, so a new row can never take a kept one by its name or key.
        var domainIds = dto.Domains.Select(d => d.Id).ToHashSet();
        var criterionIds = dto.Domains.SelectMany(d => d.Criteria).Select(c => c.Id).ToHashSet();

        for (var i = 0; i < dto.Domains.Count; i++)
        {
            var d = dto.Domains[i];
            var domain = oldDomains.FirstOrDefault(x => x.Id == d.Id) ?? oldDomains.FirstOrDefault(x =>
                !domainIds.Contains(x.Id) && string.Equals(x.Name, d.Name.Trim(), StringComparison.OrdinalIgnoreCase));
            if (domain is null) rubric.Domains.Add(domain = new RubricDomain());
            else oldDomains.Remove(domain);

            domain.Name = d.Name.Trim();
            domain.Weight = Math.Round(d.Weight, 2);
            domain.SortOrder = i + 1;
            domain.GateMinAverage = d.GateMinAverage;
            domain.GateLabel = d.GateMinAverage is null || string.IsNullOrWhiteSpace(d.GateLabel) ? null : d.GateLabel.Trim();

            for (var j = 0; j < d.Criteria.Count; j++)
            {
                var c = d.Criteria[j];
                var criterion = oldCriteria.FirstOrDefault(x => x.Id == c.Id) ?? oldCriteria.FirstOrDefault(x =>
                    !criterionIds.Contains(x.Id) && string.Equals(x.Key, c.Key.Trim(), StringComparison.OrdinalIgnoreCase));
                if (criterion is null) rubric.Criteria.Add(criterion = new RubricCriterion());
                else oldCriteria.Remove(criterion);

                criterion.Domain = domain;
                criterion.Key = c.Key.Trim();
                criterion.Label = c.Label.Trim();
                criterion.Hint = string.IsNullOrWhiteSpace(c.Hint) ? null : c.Hint.Trim();
                criterion.SortOrder = j + 1;
            }
        }

        db.RubricCriteria.RemoveRange(oldCriteria);
        db.RubricDomains.RemoveRange(oldDomains);
    }

    /// <summary>The rubric as it is now, frozen for an evaluation (#165).</summary>
    public static ScorecardSnapshot ToSnapshot(EvaluationRubric r) => new(
        ScorecardSnapshot.CurrentVersion, r.Id, r.Name, r.HiringBar, r.StrongThreshold,
        r.Domains.OrderBy(d => d.SortOrder).Select(d => new SnapshotDomain(
            d.Name, d.Weight, d.GateMinAverage, d.GateLabel,
            r.Criteria.Where(c => c.RubricDomainId == d.Id).OrderBy(c => c.SortOrder)
                .Select(c => new SnapshotCriterion(c.Key, c.Label)).ToList())).ToList(),
        r.Bands.OrderBy(b => b.SortOrder).Select(b => new SnapshotBand(b.Label, b.MinScore, b.IsGateFailureCap)).ToList());

    private static EvaluationRubricDto ToDto(EvaluationRubric r)
    {
        var domains = r.Domains.OrderBy(d => d.SortOrder).ToList();
        var ordered = domains
            .SelectMany(d => r.Criteria.Where(c => c.RubricDomainId == d.Id).OrderBy(c => c.SortOrder).Select(c => (Domain: d, Criterion: c)))
            .ToList();
        return new EvaluationRubricDto(
            r.Id,
            r.Name,
            r.Description,
            r.IsDefault,
            r.IsActive,
            ordered.Count,
            r.RoleAppliedOptions?.Count ?? 0,
            ordered.Select((x, i) => new RubricCriterionDto(
                x.Criterion.Id, r.Id, x.Domain.Name, x.Criterion.Key, x.Criterion.Label, x.Criterion.Hint, i + 1)).ToList(),
            r.CreatedAt,
            r.UpdatedAt,
            r.HiringBar,
            r.StrongThreshold,
            domains.Select(d => new RubricDomainDto(
                d.Id, d.Name, d.Weight, d.SortOrder, d.GateMinAverage, d.GateLabel,
                ordered.Where(x => x.Domain == d).Select(x => x.Criterion.Id).ToList())).ToList(),
            r.Bands.OrderBy(b => b.SortOrder).Select(b => new RubricBandDto(b.Label, b.MinScore, b.IsGateFailureCap)).ToList());
    }
}
