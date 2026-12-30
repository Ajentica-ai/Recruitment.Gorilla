namespace Recruitment.Gorilla.API.Models;

/// <summary>
/// Single-row (Id = 1) connection to the GorillaHR employee directory (#157), managed by a Super Admin. The key is stored
/// encrypted by <c>SecretProtector</c> and never returned. While the row is missing or off, the referrer fields are
/// plain text inputs.
/// </summary>
public class HrDirectorySetting
{
    public int Id { get; set; }
    public bool Enabled { get; set; }
    public string? BaseUrl { get; set; }
    /// <summary>Base64(nonce | tag | ciphertext) of the API key. Never plaintext.</summary>
    public string? ApiKeyEncrypted { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public int? UpdatedByUserId { get; set; }
}

/// <summary>
/// Where a candidate's referrer details came from. Stamped by the server on save, never accepted from the client. Null on
/// rows from before the directory existed.
/// </summary>
public static class ReferenceSources
{
    /// <summary>The employee id resolved and its email matched.</summary>
    public const string Directory = "Directory";
    /// <summary>There is an employee id, but the directory could not confirm it.</summary>
    public const string DirectoryUnverified = "DirectoryUnverified";
    /// <summary>No employee id, or one the directory does not know.</summary>
    public const string Manual = "Manual";
}
