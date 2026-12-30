using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Recruitment.Gorilla.API.Auth;
using Recruitment.Gorilla.API.Authorization;
using Recruitment.Gorilla.API.DTOs;
using Recruitment.Gorilla.API.Services;

namespace Recruitment.Gorilla.API.Controllers;

[ApiController]
[Authorize(Roles = Roles.CanWriteCandidate)]
[Route("api/candidate-drafts")]
public class CandidateDraftsController(
    CandidateDraftService draftService, CandidateEmailService candidateEmails) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedDraftsResultDto>> GetDrafts([FromQuery] DraftsFilterQuery query)
    {
        var result = await draftService.GetDraftsAsync(query);
        return Ok(result);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<CandidateDraftDto>> GetById(int id)
    {
        var draft = await draftService.GetDraftByIdAsync(id);
        if (draft == null) return NotFound($"Candidate draft #{id} not found.");
        return Ok(draft);
    }

    [HttpGet("batches")]
    public async Task<ActionResult<List<DraftBatchSummaryDto>>> GetBatches()
    {
        var batches = await draftService.GetBatchesAsync();
        return Ok(batches);
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<CandidateDraftDto>> Update(int id, [FromBody] UpdateCandidateDraftDto dto)
    {
        var (updated, error, conflict) = await draftService.UpdateDraftAsync(id, dto);
        if (conflict) return Conflict(error);
        if (error != null) return BadRequest(error);
        if (updated == null) return NotFound($"Candidate draft #{id} not found.");
        return Ok(updated);
    }

    [HttpPost("{id:int}/approve")]
    public async Task<IActionResult> Approve(int id, [FromBody] ApproveCandidateDraftDto dto)
    {
        var (candidate, error, conflict, duplicate) = await draftService.ApproveDraftAsync(id, dto);
        if (duplicate is not null) return Conflict(duplicate);
        if (conflict) return Conflict(error);
        if (error != null) return BadRequest(error);
        await candidateEmails.OnCandidateCreatedAsync(candidate!.Id);
        return Ok(new { candidateId = candidate!.Id, message = $"Successfully created candidate '{candidate.FullName}'." });
    }

    [AllowDuringMaintenance]
    [HttpPost("estimate-experience")]
    public ActionResult<EstimateExperienceResultDto> EstimateExperience([FromBody] EstimateExperienceDto dto) =>
        Ok(new EstimateExperienceResultDto(draftService.EstimateRelevantExperience(dto.Experiences)));

    [HttpPost("bulk-approve")]
    public async Task<IActionResult> BulkApprove([FromBody] BulkApproveDraftsDto dto)
    {
        if (dto.DraftIds is null or { Count: 0 })
            return BadRequest("At least one draft ID must be provided.");

        var result = await draftService.BulkApproveAsync(dto);
        foreach (var id in result.CandidateIds) await candidateEmails.OnCandidateCreatedAsync(id);
        return Ok(result);
    }

    [HttpPost("{id:int}/discard")]
    public async Task<IActionResult> Discard(int id)
    {
        return await draftService.DiscardDraftAsync(id) switch
        {
            CandidateDraftService.DiscardDraftResult.NotFound => NotFound($"Candidate draft #{id} not found."),
            CandidateDraftService.DiscardDraftResult.NotPending => Conflict("Only a pending draft can be discarded."),
            _ => Ok(new { message = $"Draft #{id} marked as discarded." }),
        };
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        return await draftService.DeleteDraftAsync(id) switch
        {
            CandidateDraftService.DeleteDraftResult.NotFound => NotFound($"Candidate draft #{id} not found."),
            CandidateDraftService.DeleteDraftResult.NotDiscarded => BadRequest("Only discarded drafts can be deleted."),
            _ => NoContent(),
        };
    }

    [HttpPost("bulk-delete")]
    public async Task<IActionResult> BulkDelete([FromBody] BulkDeleteDraftsDto dto)
    {
        if (dto.DraftIds is null or { Count: 0 })
            return BadRequest("At least one draft ID must be provided.");

        var deletedCount = await draftService.BulkDeleteAsync(dto.DraftIds);
        return Ok(new { deletedCount });
    }

    [HttpPost("bulk-discard")]
    public async Task<IActionResult> BulkDiscard([FromBody] BulkDiscardDraftsDto dto)
    {
        if (dto.DraftIds is null or { Count: 0 })
            return BadRequest("At least one draft ID must be provided.");

        var discardedCount = await draftService.BulkDiscardAsync(dto.DraftIds);
        return Ok(new { discardedCount });
    }
}
