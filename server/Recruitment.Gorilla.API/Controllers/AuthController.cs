using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Recruitment.Gorilla.API.Auth;
using Recruitment.Gorilla.API.Authorization;
using Recruitment.Gorilla.API.DTOs;
using Recruitment.Gorilla.API.Services;

namespace Recruitment.Gorilla.API.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(
    AuthService auth,
    LoginThrottle throttle,
    AuditService audit,
    CurrentUser currentUser,
    IWebHostEnvironment env,
    ILogger<AuthController> logger) : ControllerBase
{
    private const string RefreshCookie = "rg_refresh";

    [AllowAnonymous]
    [EnableRateLimiting(AuthRateLimits.Login)]
    [AllowDuringMaintenance]
    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginDto dto)
    {
        if (throttle.Begin(dto.Email, out var justBlocked) is TimeSpan wait)
        {
            if (justBlocked)
            {
                var blockedEmail = SanitizeEmail(dto.Email);
                logger.LogWarning("Sign-in for '{Email}' is paused after repeated failures.", LogPrivacy.MaskEmail(blockedEmail));
                await audit.RecordAsync("Auth.LoginThrottled", actorUserId: null, actorName: blockedEmail,
                    summary: $"Sign-in for '{blockedEmail}' paused after {LoginThrottle.MaxFailures} failed attempts");
            }
            var body = TooManyAttemptsDto.For(wait);
            Response.Headers.RetryAfter = body.RetryAfterSeconds.ToString();
            return StatusCode(StatusCodes.Status429TooManyRequests, body);
        }

        var check = await auth.CheckLoginAsync(dto.Email.Trim(), dto.Password);
        if (check.Status != LoginStatus.InvalidCredentials) throttle.Clear(dto.Email);
        if (check.Status == LoginStatus.AccountInactive)
        {
            var safeEmail = SanitizeEmail(dto.Email);
            logger.LogWarning("Login refused for inactive account '{Email}'.", LogPrivacy.MaskEmail(safeEmail));
            await audit.RecordAsync("Auth.LoginFailed", actorUserId: null, actorName: safeEmail,
                summary: $"Login refused for inactive account '{safeEmail}'");
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                code = "account_inactive",
                message = "Your account is inactive. Please contact your administrator.",
            });
        }

        var user = check.User;
        var pair = user is null ? null : await auth.CreateTokenPairAsync(user);
        if (user is null || pair is null)
        {
            var safeEmail = SanitizeEmail(dto.Email);
            logger.LogWarning("Failed login attempt for '{Email}'.", LogPrivacy.MaskEmail(safeEmail));
            await audit.RecordAsync("Auth.LoginFailed", actorUserId: null, actorName: safeEmail,
                summary: $"Failed login for '{safeEmail}'");
            return Unauthorized(new { message = "Invalid email or password." });
        }

        SetRefreshCookie(pair.RefreshToken, pair.RefreshExpiresAt);

        logger.LogInformation("User {UserId} logged in.", user.Id);
        await audit.RecordAsync("Auth.Login", user.Id, user.Name, "User", user.Id, $"'{user.Email}' logged in");
        return Ok(ToResult(pair));
    }

    [AllowAnonymous]
    [EnableRateLimiting(AuthRateLimits.Refresh)]
    [AllowDuringMaintenance]
    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh()
    {
        var raw = Request.Cookies[RefreshCookie];
        if (string.IsNullOrEmpty(raw))
            return Unauthorized(new { message = "No refresh token." });

        var pair = await auth.RefreshAsync(raw);
        if (pair is null)
        {
            DeleteRefreshCookie();
            return Unauthorized(new { message = "Invalid or expired refresh token." });
        }

        if (pair.SetsCookie) SetRefreshCookie(pair.RefreshToken, pair.RefreshExpiresAt);
        return Ok(ToResult(pair));
    }

    [AllowAnonymous]
    [AllowDuringMaintenance]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        var raw = Request.Cookies[RefreshCookie];
        if (!string.IsNullOrEmpty(raw))
            await auth.RevokeAsync(raw);

        DeleteRefreshCookie();
        return NoContent();
    }

    /// <summary>
    /// Self-service password change. Reachable while a forced password change is pending
    /// (see <see cref="Authorization.PasswordChangedRequirement"/>); requires authentication.
    /// </summary>
    [Authorize]
    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordDto dto)
    {
        if (currentUser.UserId is not int userId)
            return Unauthorized();

        if (string.IsNullOrWhiteSpace(dto.NewPassword) || dto.NewPassword.Length < 8)
            return BadRequest(new { message = "New password must be at least 8 characters." });

        var (result, pair) = await auth.ChangePasswordAsync(userId, dto.CurrentPassword, dto.NewPassword);
        if (result == AuthService.ChangePasswordResult.Success)
        {
            await audit.RecordAsync("Auth.PasswordChanged", "User", userId, "Changed own password");
            SetRefreshCookie(pair!.RefreshToken, pair.RefreshExpiresAt);
            return Ok(ToResult(pair));
        }
        return result switch
        {
            AuthService.ChangePasswordResult.WrongCurrentPassword =>
                BadRequest(new { message = "Current password is incorrect." }),
            _ => Unauthorized(),
        };
    }

    private static string SanitizeEmail(string email)
    {
        var s = new string(email.Where(c => c != '\r' && c != '\n' && c != '\t').ToArray());
        return s.Length > 200 ? s[..200] : s;
    }

    private static AuthResultDto ToResult(TokenPair pair) => new(
        pair.AccessToken,
        pair.User.Id,
        pair.User.Name,
        pair.User.Email,
        pair.User.Roles.Select(r => r.Role).ToArray(),
        pair.User.MustChangePassword,
        pair.AccessExpiresAt);

    private void SetRefreshCookie(string token, DateTime expiresAt) =>
        Response.Cookies.Append(RefreshCookie, token, BuildCookieOptions(expiresAt));

    private void DeleteRefreshCookie() =>
        Response.Cookies.Append(RefreshCookie, "", BuildCookieOptions(DateTime.UtcNow.AddDays(-1)));

    private CookieOptions BuildCookieOptions(DateTime expiresAt) => new()
    {
        HttpOnly = true,
        // Secure requires HTTPS; disabled in Development where the dev server is http.
        Secure = !env.IsDevelopment(),
        SameSite = SameSiteMode.Strict,
        Path = "/api/auth",
        Expires = expiresAt,
    };
}
