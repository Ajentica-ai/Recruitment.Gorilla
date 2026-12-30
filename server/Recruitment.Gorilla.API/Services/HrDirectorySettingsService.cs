using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Recruitment.Gorilla.API.Data;
using Recruitment.Gorilla.API.DTOs;
using Recruitment.Gorilla.API.Models;

namespace Recruitment.Gorilla.API.Services;

/// <summary>The connection in effect, or null when the directory is not set up or is switched off.</summary>
public interface IHrDirectorySettingsResolver
{
    /// <param name="evenIfDisabled">For the Test button, which has to work before the switch is turned on.</param>
    Task<HrDirectoryOptions?> ResolveAsync(bool evenIfDisabled = false);
}

/// <summary>
/// The saved row decides once it exists, so switching it off really is off. Only without a row does the "HrDirectory"
/// config section apply.
/// </summary>
public class HrDirectorySettingsResolver(
    AppDbContext db, SecretProtector protector, IOptions<HrDirectoryOptions> fallback, IHostEnvironment environment,
    ILogger<HrDirectorySettingsResolver> logger) : IHrDirectorySettingsResolver
{
    public const int RowId = 1;

    public async Task<HrDirectoryOptions?> ResolveAsync(bool evenIfDisabled = false)
    {
        var row = await db.HrDirectorySettings.AsNoTracking().FirstOrDefaultAsync(s => s.Id == RowId);
        string? baseUrl, key;
        if (row is null)
        {
            (baseUrl, key) = (fallback.Value.BaseUrl, fallback.Value.ApiKey);
        }
        else
        {
            if (!row.Enabled && !evenIfDisabled) return null;
            baseUrl = row.BaseUrl;
            try
            {
                key = string.IsNullOrEmpty(row.ApiKeyEncrypted) ? null : protector.Unprotect(row.ApiKeyEncrypted);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not decrypt the stored employee directory key; the lookup is off until it is entered again.");
                return null;
            }
        }

        // Checked again here, not only on save: a database copied out of a development machine may hold an http address.
        return string.IsNullOrWhiteSpace(key) || !IsAllowedUrl(baseUrl, environment.IsDevelopment())
            ? null
            : new HrDirectoryOptions { BaseUrl = baseUrl!, ApiKey = key };
    }

    /// <summary>
    /// A plain absolute https address. In Development, http is also accepted for this machine itself, so the lookup can be
    /// tried against a local mock.
    /// </summary>
    public static bool IsAllowedUrl(string? url, bool isDevelopment) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttps || (isDevelopment && uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)) &&
        uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0;
}

/// <summary>Super Admin control of the directory connection. Reads never expose the key.</summary>
public class HrDirectorySettingsService(
    AppDbContext db, SecretProtector protector, IOptions<HrDirectoryOptions> fallback, IHostEnvironment environment, AuditService audit)
{
    public async Task<HrDirectorySettingsDto> GetAsync()
    {
        var row = await db.HrDirectorySettings.AsNoTracking().FirstOrDefaultAsync(s => s.Id == HrDirectorySettingsResolver.RowId);
        var configured = !string.IsNullOrWhiteSpace(fallback.Value.BaseUrl) && !string.IsNullOrWhiteSpace(fallback.Value.ApiKey);
        return row is null
            ? new HrDirectorySettingsDto(configured, fallback.Value.BaseUrl, ApiKeySet: false, ConfigFallback: configured, UpdatedAt: null)
            : new HrDirectorySettingsDto(row.Enabled, row.BaseUrl ?? "", !string.IsNullOrEmpty(row.ApiKeyEncrypted), ConfigFallback: false, row.UpdatedAt);
    }

    /// <summary>Saves the settings, or returns why they cannot be saved.</summary>
    public async Task<string?> SaveAsync(UpsertHrDirectorySettingsDto dto, int? actorUserId)
    {
        var baseUrl = string.IsNullOrWhiteSpace(dto.BaseUrl) ? null : dto.BaseUrl.Trim();
        var key = string.IsNullOrWhiteSpace(dto.ApiKey) ? null : dto.ApiKey.Trim();

        if (baseUrl is not null && !HrDirectorySettingsResolver.IsAllowedUrl(baseUrl, environment.IsDevelopment()))
            return "The directory address must be a plain https:// address (no credentials, query, or fragment).";
        if (baseUrl?.Length > 500) return "The directory address is too long.";
        // Leaves room in the 1000-character column for encryption overhead. Only visible ASCII can go in a header.
        if (key is not null && (key.Length > 500 || key.Any(c => c is < '!' or > '~')))
            return "The API key must be at most 500 characters, without spaces.";

        var row = await db.HrDirectorySettings.FirstOrDefaultAsync(s => s.Id == HrDirectorySettingsResolver.RowId);

        // A key was only ever approved for the address it was entered with.
        if (key is null && !string.IsNullOrEmpty(row?.ApiKeyEncrypted) && Origin(row.BaseUrl) != Origin(baseUrl))
            return "The directory address changed. Enter the API key again to confirm sending it to the new address.";
        if (dto.Enabled && (baseUrl is null || (key is null && string.IsNullOrEmpty(row?.ApiKeyEncrypted))))
            return "Enter the directory address and API key before switching the lookup on.";

        if (row is null)
        {
            row = new HrDirectorySetting { Id = HrDirectorySettingsResolver.RowId };
            db.HrDirectorySettings.Add(row);
        }
        row.Enabled = dto.Enabled;
        row.BaseUrl = baseUrl;
        if (key is not null) row.ApiKeyEncrypted = protector.Protect(key);
        row.UpdatedAt = DateTime.UtcNow;
        row.UpdatedByUserId = actorUserId;
        await db.SaveChangesAsync();

        await audit.RecordAsync("Config.HrDirectoryUpdated", "HrDirectorySetting", row.Id,
            $"Updated the employee directory (enabled {row.Enabled}, key replaced {key is not null}" +
            (Origin(baseUrl) is string origin ? $", host '{origin}')" : ")"));
        return null;
    }

    private static string? Origin(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.GetLeftPart(UriPartial.Authority).ToLowerInvariant() : null;
}
