using Microsoft.EntityFrameworkCore;
using Recruitment.Gorilla.API.Data;
using Recruitment.Gorilla.API.DTOs;
using Recruitment.Gorilla.API.Models;

namespace Recruitment.Gorilla.API.Services;

/// <summary>
/// Maintenance mode: while it is on, the API answers reads only (see <c>MaintenanceFilter</c>). Read from the database
/// each time, so a switch takes effect at once on every running instance and survives a restart.
/// </summary>
public class MaintenanceService(AppDbContext db, AuditService audit)
{
    private const int RowId = 1;

    public Task<bool> IsEnabledAsync() => db.MaintenanceSettings.AnyAsync(s => s.Id == RowId && s.Enabled);

    public async Task<MaintenanceStatusDto> GetAsync()
    {
        var row = await db.MaintenanceSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Id == RowId);
        return new MaintenanceStatusDto(row?.Enabled ?? false, row?.UpdatedAt);
    }

    /// <summary>Switches it on or off. Setting the state it is already in changes and records nothing.</summary>
    public async Task<MaintenanceStatusDto> SetAsync(bool enabled, int? actorUserId)
    {
        var row = await db.MaintenanceSettings.FirstOrDefaultAsync(s => s.Id == RowId);
        if ((row?.Enabled ?? false) == enabled) return new MaintenanceStatusDto(enabled, row?.UpdatedAt);

        if (row is null)
        {
            row = new MaintenanceSetting { Id = RowId };
            db.MaintenanceSettings.Add(row);
        }
        row.Enabled = enabled;
        row.UpdatedAt = DateTime.UtcNow;
        row.UpdatedByUserId = actorUserId;
        await db.SaveChangesAsync();

        await audit.RecordAsync(enabled ? "System.MaintenanceOn" : "System.MaintenanceOff", "MaintenanceSetting", row.Id,
            $"Turned maintenance mode {(enabled ? "on" : "off")}");
        return new MaintenanceStatusDto(row.Enabled, row.UpdatedAt);
    }
}
