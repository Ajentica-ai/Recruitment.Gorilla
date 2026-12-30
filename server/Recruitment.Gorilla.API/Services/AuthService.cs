using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.IdentityModel.Tokens;
using Recruitment.Gorilla.API.Auth;
using Recruitment.Gorilla.API.Data;
using Recruitment.Gorilla.API.Models;

namespace Recruitment.Gorilla.API.Services;

public record TokenPair(
    string AccessToken,
    DateTime AccessExpiresAt,
    string RefreshToken,
    DateTime RefreshExpiresAt,
    User User)
{
    /// <summary>
    /// False when the refresh token is the one the caller sent, already replaced by a request that ran at the same moment
    /// (#284). That request's cookie is the one to keep, so this answer must not set or clear it.
    /// </summary>
    public bool SetsCookie { get; init; } = true;
}

public enum LoginStatus { Success, InvalidCredentials, AccountInactive }

/// <summary><see cref="User"/> is set only for <see cref="LoginStatus.Success"/>.</summary>
public record LoginCheck(LoginStatus Status, User? User);

public class AuthService(
    AppDbContext db, IConfiguration config, EmailService emailService, Func<string, string, bool>? verifyPassword = null)
{
    /// <summary>A real hash of a password nobody has, checked when there is no account to check against (#267).</summary>
    private static readonly string NobodysHash = PasswordHasher.Hash(Guid.NewGuid().ToString());

    // Replaced only by tests, to see what was checked.
    private readonly Func<string, string, bool> _verifyPassword = verifyPassword ?? PasswordHasher.Verify;

    /// <summary>
    /// How long a refresh token still gets an access token after it was replaced (#284). Tabs share one cookie, so two can
    /// send the same token at once. Long enough for a slow answer, short enough to be no use to someone who copied it.
    /// </summary>
    public static readonly TimeSpan RotationGrace = TimeSpan.FromSeconds(30);

    private int AccessTokenMinutes => config.GetValue("Jwt:AccessTokenMinutes", 15);
    private int RefreshTokenDays => config.GetValue("Jwt:RefreshTokenDays", 7);

    // ----- Credentials -----

    /// <summary>Returns the user when the email matches an active account with the given password; otherwise null.</summary>
    public async Task<User?> VerifyCredentialsAsync(string email, string password) =>
        (await CheckLoginAsync(email, password)).User;

    /// <summary>
    /// Checks a login attempt. The password is verified BEFORE the active flag, so an inactive account is
    /// reported as such only to someone who already holds its correct password. A wrong password, or an
    /// unknown email, is always <see cref="LoginStatus.InvalidCredentials"/>, which keeps the message from
    /// revealing which emails exist or have been deactivated. The time it takes does not either: an unknown email still
    /// has a password checked, against a hash nobody can match (#267).
    /// </summary>
    public async Task<LoginCheck> CheckLoginAsync(string email, string password)
    {
        var user = await db.Users
            .Include(u => u.Roles)
            .FirstOrDefaultAsync(u => u.Email == email);

        // The database compares emails loosely ("jané" finds "jane"). Only the email as stored signs in; otherwise every
        // variant would get its own five tries against the same account.
        if (user is not null && !string.Equals(user.Email.Trim(), email.Trim(), StringComparison.OrdinalIgnoreCase))
            user = null;

        var passwordMatches = _verifyPassword(password, user?.PasswordHash ?? NobodysHash);
        if (user is null || !passwordMatches)
            return new LoginCheck(LoginStatus.InvalidCredentials, null);

        return user.IsActive
            ? new LoginCheck(LoginStatus.Success, user)
            : new LoginCheck(LoginStatus.AccountInactive, null);
    }

    // ----- Token issuance -----

    /// <summary>
    /// Signs in a user whose password was just checked. Null when the password was replaced, or the account deactivated,
    /// since that check: the session would otherwise be stored after the change ended all the others.
    /// </summary>
    public async Task<TokenPair?> CreateTokenPairAsync(User user)
    {
        await using var tx = await BeginIfNoneAsync();
        // Also holds the user's row, so a change that starts now waits and then ends this session with the rest.
        var now = DateTime.UtcNow;
        var current = await db.Users
            .Where(u => u.Id == user.Id && u.IsActive && u.PasswordHash == user.PasswordHash)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.LastLoginAt, now));
        if (current == 0) return null;

        var (accessToken, accessExpires) = CreateAccessToken(user);
        var (rawRefresh, refreshExpires) = await IssueRefreshTokenAsync(user);
        if (tx is not null) await tx.CommitAsync();
        return new TokenPair(accessToken, accessExpires, rawRefresh, refreshExpires, user);
    }

    private (string Token, DateTime ExpiresAt) CreateAccessToken(User user)
    {
        var key = config["Jwt:Key"]!;
        var expiresAt = DateTime.UtcNow.AddMinutes(AccessTokenMinutes);
        var creds = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
            SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new(ClaimTypes.Name, user.Name),
            new(ClaimTypes.Email, user.Email),
            new(PasswordVersion.Claim, PasswordVersion.Of(user.PasswordChangedAt)),
        };
        claims.AddRange(user.Roles.Select(r => new Claim(ClaimTypes.Role, r.Role)));
        if (user.MustChangePassword)
            claims.Add(new Claim("must_change_password", "true"));

        var token = new JwtSecurityToken(
            issuer: config["Jwt:Issuer"],
            audience: config["Jwt:Audience"],
            claims: claims,
            expires: expiresAt,
            signingCredentials: creds);

        return (new JwtSecurityTokenHandler().WriteToken(token), expiresAt);
    }

    private async Task<(string RawToken, DateTime ExpiresAt)> IssueRefreshTokenAsync(User user)
    {
        var raw = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var expiresAt = DateTime.UtcNow.AddDays(RefreshTokenDays);

        db.RefreshTokens.Add(new RefreshToken
        {
            TokenHash = HashToken(raw),
            Username = user.Id.ToString(),
            ExpiresAt = expiresAt,
        });
        await db.SaveChangesAsync();

        return (raw, expiresAt);
    }

    // ----- Rotation / revocation -----

    /// <summary>
    /// Validates and rotates a refresh token, rebuilding the access token from the user's
    /// current roles and active state. Returns a new pair, or null if invalid/inactive. A token replaced within
    /// <see cref="RotationGrace"/> gets an access token but no new refresh token, and only while the token that replaced it
    /// still works: signing out, a password change or a deactivation ends that too.
    /// </summary>
    public async Task<TokenPair?> RefreshAsync(string rawRefreshToken)
    {
        var hash = HashToken(rawRefreshToken);
        for (var attempt = 0; ; attempt++)
        {
            // AsNoTracking so ExecuteUpdateAsync bulk revocations (password change, deactivation) are
            // immediately visible even when the same DbContext issued the original token.
            var existing = await db.RefreshTokens.AsNoTracking().FirstOrDefaultAsync(t => t.TokenHash == hash);

            if (existing is null)
                return null;
            var justReplaced = !existing.IsActive;
            if (justReplaced && !(await LatestAsync(existing)).IsActive)
                return null;

            // Re-load the user so role changes / deactivation take effect on the next refresh.
            User? user = null;
            if (int.TryParse(existing.Username, out var userId))
                user = await db.Users.Include(u => u.Roles).FirstOrDefaultAsync(u => u.Id == userId);

            if (user is null || !user.IsActive)
            {
                var now = DateTime.UtcNow;
                await db.RefreshTokens
                    .Where(t => t.Id == existing.Id && t.RevokedAt == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now));
                return null;
            }

            var rotated = justReplaced ? (rawRefreshToken, existing.ExpiresAt) : await RotateAsync(existing, user);
            if (rotated is null && attempt == 0)
                continue; // Another request replaced it between the read and the update. Read what it is now.
            if (rotated is not var (refreshToken, refreshExpires))
                return null;

            var (accessToken, accessExpires) = CreateAccessToken(user);
            return new TokenPair(accessToken, accessExpires, refreshToken, refreshExpires, user) { SetsCookie = !justReplaced };
        }
    }

    /// <summary>The token now in use after <paramref name="token"/> was replaced, or itself when it was not replaced lately.</summary>
    private async Task<RefreshToken> LatestAsync(RefreshToken token)
    {
        while (token is { ReplacedByTokenHash: string next, RevokedAt: DateTime revoked }
               && DateTime.UtcNow - revoked <= RotationGrace
               && await db.RefreshTokens.AsNoTracking().FirstOrDefaultAsync(t => t.TokenHash == next) is { } replacement)
            token = replacement;
        return token;
    }

    private async Task<IDbContextTransaction?> BeginIfNoneAsync() =>
        db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync() : null;

    /// <summary>Replaces the token, or returns null when another request already did.</summary>
    private async Task<(string RawToken, DateTime ExpiresAt)?> RotateAsync(RefreshToken current, User user)
    {
        var newRaw = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var newHash = HashToken(newRaw);
        var expiresAt = DateTime.UtcNow.AddDays(RefreshTokenDays);
        var now = DateTime.UtcNow;

        // One transaction, so whoever waits on this row sees the new token as soon as it sees this one replaced.
        await using var tx = await BeginIfNoneAsync();

        // Use ExecuteUpdateAsync so this works whether or not the entity is already tracked.
        var claimed = await db.RefreshTokens
            .Where(t => t.Id == current.Id && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.RevokedAt, now)
                .SetProperty(t => t.ReplacedByTokenHash, newHash));
        if (claimed == 0)
            return null;

        db.RefreshTokens.Add(new RefreshToken
        {
            TokenHash = newHash,
            Username = user.Id.ToString(),
            ExpiresAt = expiresAt,
        });
        await db.SaveChangesAsync();
        if (tx is not null) await tx.CommitAsync();

        return (newRaw, expiresAt);
    }

    /// <summary>
    /// Ends the session this token belongs to. When another tab replaced the token a moment ago, the one that replaced it is
    /// ended too, or signing out would leave the session open (#284).
    /// </summary>
    public async Task RevokeAsync(string rawRefreshToken)
    {
        var hash = HashToken(rawRefreshToken);
        var token = await db.RefreshTokens.AsNoTracking().FirstOrDefaultAsync(t => t.TokenHash == hash);
        while (token is not null)
        {
            var now = DateTime.UtcNow;
            var id = token.Id;
            var ended = await db.RefreshTokens
                .Where(t => t.Id == id && t.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now));
            if (ended > 0) return;

            // Already ended. Read again: it may have been replaced between the read and the update.
            token = await db.RefreshTokens.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id);
            var latest = token is null ? null : await LatestAsync(token);
            token = latest is null || latest.Id == id ? null : latest;
        }
    }

    // ----- Password change (self-service) -----

    public enum ChangePasswordResult { Success, UserNotFound, WrongCurrentPassword }

    /// <summary>
    /// Changes the caller's own password. Revokes all existing refresh tokens for the user,
    /// then issues a fresh pair so the caller stays signed in. Other sessions are terminated.
    /// </summary>
    public async Task<(ChangePasswordResult Result, TokenPair? Pair)> ChangePasswordAsync(
        int userId, string currentPassword, string newPassword)
    {
        var user = await db.Users.Include(u => u.Roles).FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null) return (ChangePasswordResult.UserNotFound, null);

        if (!PasswordHasher.Verify(currentPassword, user.PasswordHash))
            return (ChangePasswordResult.WrongCurrentPassword, null);

        // Saved first and together with the revocation: nobody can sign in with the old password in between.
        await using var tx = await BeginIfNoneAsync();
        var now = PasswordVersion.Now();
        user.PasswordHash = PasswordHasher.Hash(newPassword);
        user.MustChangePassword = false;
        user.UpdatedAt = now;
        user.PasswordChangedAt = now;
        await db.SaveChangesAsync();

        await db.RefreshTokens
            .Where(t => t.Username == userId.ToString() && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now));

        var (rawRefresh, refreshExpires) = await IssueRefreshTokenAsync(user);
        var (accessToken, accessExpires) = CreateAccessToken(user);
        if (tx is not null) await tx.CommitAsync();
        var pair = new TokenPair(accessToken, accessExpires, rawRefresh, refreshExpires, user);

        var (subject, html) = EmailTemplates.PasswordChanged(user.Name);
        await emailService.SendAsync(user.Email, user.Name, subject, html);

        return (ChangePasswordResult.Success, pair);
    }

    private static string HashToken(string raw) =>
        Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));
}
