using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Recruitment.Gorilla.API.Auth;
using Recruitment.Gorilla.API.DTOs;
using Recruitment.Gorilla.API.Services;

namespace Recruitment.Gorilla.API.Controllers;

/// <summary>Emails sent to one candidate (#15). Scoped like the candidate: outside the caller's access is a 404.</summary>
[ApiController]
[Authorize(Roles = Roles.CanWriteCandidate)]
[Route("api/candidates")]
public class CandidateEmailsController(
    CandidateEmailService emails, CandidateService candidates, CurrentUser currentUser) : ControllerBase
{
    private async Task<bool> CanAccessAsync(int candidateId) =>
        await candidates.GetCurrentStatusIfAccessibleAsync(
            candidateId, currentUser.IsInAnyRole(Roles.SuperAdmin, Roles.Admin) ? null : currentUser.UserId ?? 0) is not null;

    [HttpGet("email-options")]
    public async Task<IActionResult> Options() => Ok(await emails.GetOptionsAsync());

    [HttpGet("{id:int}/emails")]
    public async Task<IActionResult> Log(int id) =>
        await CanAccessAsync(id) ? Ok(await emails.GetLogAsync(id)) : NotFound();

    [HttpGet("{id:int}/emails/draft")]
    public async Task<IActionResult> Draft(int id, [FromQuery] string template)
    {
        if (!await CanAccessAsync(id)) return NotFound();
        var (draft, error) = await emails.RenderAsync(id, template);
        return error is null ? Ok(draft) : BadRequest(new { message = error });
    }

    [HttpPost("{id:int}/emails")]
    public async Task<IActionResult> Send(int id, [FromBody] SendCandidateEmailDto dto)
    {
        if (!await CanAccessAsync(id)) return NotFound();
        return await emails.SendAsync(id, dto) is string error ? BadRequest(new { message = error }) : Ok(await emails.GetLogAsync(id));
    }

    [HttpPost("{id:int}/emails/{emailId:int}/resend")]
    public async Task<IActionResult> Resend(int id, int emailId)
    {
        if (!await CanAccessAsync(id)) return NotFound();
        var (notFound, error) = await emails.ResendAsync(id, emailId);
        if (notFound) return NotFound();
        return error is null ? Ok(await emails.GetLogAsync(id)) : BadRequest(new { message = error });
    }
}
