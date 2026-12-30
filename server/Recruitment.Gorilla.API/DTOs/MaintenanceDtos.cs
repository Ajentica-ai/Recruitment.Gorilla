using System.Text.Json.Serialization;

namespace Recruitment.Gorilla.API.DTOs;

/// <param name="UpdatedAt">When it was last switched on or off; null when it never was.</param>
public record MaintenanceStatusDto(bool Enabled, DateTime? UpdatedAt);

/// <param name="Enabled">Required, so a body without it is refused instead of read as "off".</param>
public record SetMaintenanceDto([property: JsonRequired] bool Enabled);
