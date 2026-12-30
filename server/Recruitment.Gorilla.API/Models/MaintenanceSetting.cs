namespace Recruitment.Gorilla.API.Models;

/// <summary>
/// Single-row (Id = 1) switch that makes the whole platform read-only. A missing row means off.
/// </summary>
public class MaintenanceSetting
{
    public int Id { get; set; }
    public bool Enabled { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public int? UpdatedByUserId { get; set; }
}
