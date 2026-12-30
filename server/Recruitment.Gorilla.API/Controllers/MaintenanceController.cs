using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Recruitment.Gorilla.API.Auth;
using Recruitment.Gorilla.API.Authorization;
using Recruitment.Gorilla.API.DTOs;
using Recruitment.Gorilla.API.Services;

namespace Recruitment.Gorilla.API.Controllers;

[ApiController]
[Authorize]
[Route("api/maintenance")]
public class MaintenanceController(
    MaintenanceService maintenance, CurrentUser currentUser, ILogger<MaintenanceController> logger) : ControllerBase
{
    /// <summary>Every role: the banner and the disabled buttons depend on it.</summary>
    [HttpGet]
    public async Task<IActionResult> Get() => Ok(await maintenance.GetAsync());

    [Authorize(Roles = Roles.AdminOrAbove)]
    [AllowDuringMaintenance]
    [HttpPut]
    public async Task<IActionResult> Set([FromBody] SetMaintenanceDto dto)
    {
        var status = await maintenance.SetAsync(dto.Enabled, currentUser.UserId);
        logger.LogInformation("Maintenance mode set to {Enabled} by user {UserId}.", status.Enabled, currentUser.UserId);
        return Ok(status);
    }
}
