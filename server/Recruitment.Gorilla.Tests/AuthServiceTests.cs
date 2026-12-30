using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Recruitment.Gorilla.API.Auth;
using Recruitment.Gorilla.API.Models;
using Recruitment.Gorilla.API.Services;
using Recruitment.Gorilla.Tests.Infrastructure;

namespace Recruitment.Gorilla.Tests;

/// <summary>AuthService: credential verification, JWT issuance, refresh rotation/revocation, change-password.</summary>
public class AuthServiceTests(MySqlDatabaseFixture fixture) : DbTestBase(fixture)
{
    private AuthService Auth()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Key"] = "rg-auth-test-signing-key-32bytes-minimum!!",
                ["Jwt:Issuer"] = "i",
                ["Jwt:Audience"] = "a",
            }).Build();
        return new AuthService(Db, config, TestEmail());
    }

    private User SeedUser(string password, string role = "Recruiter", bool active = true)
    {
        var user = new User
        {
            Name = $"U-{Guid.NewGuid():N}",
            Email = $"{Guid.NewGuid():N}@test.local",
            PasswordHash = PasswordHasher.Hash(password),
            IsActive = active,
            Roles = [new UserRole { Role = role }],
        };
        Db.Users.Add(user);
        Db.SaveChanges();
        return user;
    }

    [Fact]
    public async Task VerifyCredentials_accepts_correct_rejects_wrong_and_inactive()
    {
        var user = SeedUser("correct-horse");
        Assert.NotNull(await Auth().VerifyCredentialsAsync(user.Email, "correct-horse"));
        Assert.Null(await Auth().VerifyCredentialsAsync(user.Email, "nope"));

        var inactive = SeedUser("pw", active: false);
        Assert.Null(await Auth().VerifyCredentialsAsync(inactive.Email, "pw"));
    }

    [Fact]
    public async Task CheckLogin_reports_an_inactive_account_only_after_the_password_is_verified()
    {
        var active = SeedUser("correct-horse");
        var ok = await Auth().CheckLoginAsync(active.Email, "correct-horse");
        Assert.Equal(LoginStatus.Success, ok.Status);
        Assert.NotNull(ok.User);

        var inactive = SeedUser("pw", active: false);
        var inactiveCorrect = await Auth().CheckLoginAsync(inactive.Email, "pw");
        Assert.Equal(LoginStatus.AccountInactive, inactiveCorrect.Status);
        Assert.Null(inactiveCorrect.User); // never hand back a user to sign in

        // Without the right password, an inactive account looks exactly like any other failure,
        // so the message cannot be used to discover which emails exist or are deactivated.
        Assert.Equal(LoginStatus.InvalidCredentials, (await Auth().CheckLoginAsync(inactive.Email, "wrong")).Status);
        Assert.Equal(LoginStatus.InvalidCredentials, (await Auth().CheckLoginAsync(active.Email, "wrong")).Status);
        Assert.Equal(LoginStatus.InvalidCredentials, (await Auth().CheckLoginAsync("nobody@test.local", "pw")).Status);
    }

    [Fact]
    public async Task CreateTokenPair_issues_a_jwt_with_role_claims_and_stores_a_refresh_token()
    {
        var user = SeedUser("pw", role: Roles.Admin);
        var pair = (await Auth().CreateTokenPairAsync(user))!;

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(pair.AccessToken);
        Assert.Equal(user.Id.ToString(), jwt.Claims.First(c => c.Type == "sub").Value);
        Assert.Contains(jwt.Claims, c => c.Type == ClaimTypes.Role && c.Value == Roles.Admin);

        Assert.True(await Db.RefreshTokens.AnyAsync(t => t.Username == user.Id.ToString()));
    }

    [Fact]
    public async Task Refresh_rotates_the_token_old_revoked_new_active()
    {
        var user = SeedUser("pw");
        var pair = (await Auth().CreateTokenPairAsync(user))!;

        var refreshed = await Auth().RefreshAsync(pair.RefreshToken);
        Assert.NotNull(refreshed);
        Assert.NotEqual(pair.RefreshToken, refreshed!.RefreshToken);

        var tokens = await Db.RefreshTokens.AsNoTracking().Where(t => t.Username == user.Id.ToString()).ToListAsync();
        Assert.Equal(2, tokens.Count);                       // old + new
        Assert.Equal(1, tokens.Count(t => t.IsActive));       // exactly one still active
        Assert.Contains(tokens, t => t.RevokedAt != null && t.ReplacedByTokenHash != null);
    }

    // ----- Two tabs, one cookie (#284) -----

    [Fact]
    public async Task A_token_replaced_a_moment_ago_gets_access_but_no_new_refresh_token()
    {
        var user = SeedUser("pw");
        var pair = (await Auth().CreateTokenPairAsync(user))!;
        var first = await Auth().RefreshAsync(pair.RefreshToken);

        var second = await Auth().RefreshAsync(pair.RefreshToken);

        Assert.True(first!.SetsCookie);
        Assert.NotNull(second);
        Assert.False(second!.SetsCookie);
        Assert.Equal(2, await Db.RefreshTokens.CountAsync(t => t.Username == user.Id.ToString()));
        // And still when the other tab has renewed once more in the meantime.
        Assert.NotNull(await Auth().RefreshAsync(first.RefreshToken));
        Assert.NotNull(await Auth().RefreshAsync(pair.RefreshToken));
    }

    [Fact]
    public async Task A_replaced_token_stops_working_after_the_grace_period()
    {
        var user = SeedUser("pw");
        var pair = (await Auth().CreateTokenPairAsync(user))!;
        await Auth().RefreshAsync(pair.RefreshToken);

        var past = DateTime.UtcNow - AuthService.RotationGrace - TimeSpan.FromSeconds(1);
        await Db.RefreshTokens.Where(t => t.ReplacedByTokenHash != null && t.Username == user.Id.ToString())
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, past));

        Assert.Null(await Auth().RefreshAsync(pair.RefreshToken));
    }

    [Theory]
    [InlineData("sign out")]
    [InlineData("sign out with the replaced token")]
    [InlineData("password change")]
    [InlineData("deactivation")]
    public async Task A_replaced_token_does_not_outlive_its_session(string how)
    {
        var user = SeedUser("old-pw");
        var pair = (await Auth().CreateTokenPairAsync(user))!;
        var next = await Auth().RefreshAsync(pair.RefreshToken);

        switch (how)
        {
            case "sign out": await Auth().RevokeAsync(next!.RefreshToken); break;
            case "sign out with the replaced token": await Auth().RevokeAsync(pair.RefreshToken); break;
            case "password change": await Auth().ChangePasswordAsync(user.Id, "old-pw", "new-pw"); break;
            default:
                await new UserService(Db, TestEmail()).UpdateAsync(
                    user.Id, new Recruitment.Gorilla.API.DTOs.UpdateUserDto(user.Name, [Roles.Recruiter], false));
                break;
        }

        Assert.Null(await Auth().RefreshAsync(pair.RefreshToken));
        Assert.Null(await Auth().RefreshAsync(next!.RefreshToken));
    }

    [Fact]
    public async Task Refresh_returns_null_for_an_unknown_token()
    {
        Assert.Null(await Auth().RefreshAsync("this-token-was-never-issued"));
    }

    [Fact]
    public async Task Refresh_revokes_and_denies_a_deactivated_user()
    {
        var user = SeedUser("pw");
        var pair = (await Auth().CreateTokenPairAsync(user))!;

        user.IsActive = false;
        await Db.SaveChangesAsync();

        Assert.Null(await Auth().RefreshAsync(pair.RefreshToken));
        var tokens = await Db.RefreshTokens.AsNoTracking().Where(t => t.Username == user.Id.ToString()).ToListAsync();
        Assert.All(tokens, t => Assert.False(t.IsActive));
    }

    [Fact]
    public async Task Revoke_disables_the_refresh_token()
    {
        var user = SeedUser("pw");
        var pair = (await Auth().CreateTokenPairAsync(user))!;

        await Auth().RevokeAsync(pair.RefreshToken);

        Assert.Null(await Auth().RefreshAsync(pair.RefreshToken));
    }

    [Fact]
    public async Task Deactivate_via_UserService_immediately_revokes_all_refresh_tokens()
    {
        var user = SeedUser("pw");
        var pair = (await Auth().CreateTokenPairAsync(user))!;

        // Confirm the token is active before deactivation.
        Assert.True(await Db.RefreshTokens.AnyAsync(t => t.Username == user.Id.ToString() && t.RevokedAt == null));

        var userService = new UserService(Db, TestEmail());
        var dto = new Recruitment.Gorilla.API.DTOs.UpdateUserDto(user.Name, [Roles.Recruiter], false);
        var result = await userService.UpdateAsync(user.Id, dto);

        Assert.Null(result.Error);
        // AsNoTracking bypasses EF's first-level cache so ExecuteUpdateAsync's direct SQL is visible.
        var tokens = await Db.RefreshTokens.AsNoTracking()
            .Where(t => t.Username == user.Id.ToString()).ToListAsync();
        Assert.NotEmpty(tokens);
        Assert.All(tokens, t => Assert.NotNull(t.RevokedAt));
    }

    [Fact]
    public async Task ChangePassword_updates_the_hash_or_reports_the_reason()
    {
        var user = SeedUser("old-pw");

        var (wrongPw, _) = await Auth().ChangePasswordAsync(user.Id, "not-old", "new-pw");
        Assert.Equal(AuthService.ChangePasswordResult.WrongCurrentPassword, wrongPw);

        var (notFound, _) = await Auth().ChangePasswordAsync(999999, "x", "y");
        Assert.Equal(AuthService.ChangePasswordResult.UserNotFound, notFound);

        var (ok, pair) = await Auth().ChangePasswordAsync(user.Id, "old-pw", "new-pw");
        Assert.Equal(AuthService.ChangePasswordResult.Success, ok);
        Assert.NotNull(pair);
        var reloaded = await Db.Users.FindAsync(user.Id);
        Assert.True(PasswordHasher.Verify("new-pw", reloaded!.PasswordHash));
    }

    [Fact]
    public async Task ChangePassword_revokes_other_sessions_and_keeps_a_fresh_session_for_the_caller()
    {
        var user = SeedUser("old-pw");
        var auth = Auth();

        var session1 = (await auth.CreateTokenPairAsync(user))!;
        var session2 = (await auth.CreateTokenPairAsync(user))!;

        var (result, newPair) = await auth.ChangePasswordAsync(user.Id, "old-pw", "new-pw");

        Assert.Equal(AuthService.ChangePasswordResult.Success, result);
        Assert.NotNull(newPair);

        // Both old sessions die.
        Assert.Null(await auth.RefreshAsync(session1.RefreshToken));
        Assert.Null(await auth.RefreshAsync(session2.RefreshToken));

        // The caller's new session is valid.
        Assert.NotNull(await auth.RefreshAsync(newPair!.RefreshToken));
    }

    [Fact]
    public async Task ChangePassword_sets_PasswordChangedAt()
    {
        var user = SeedUser("old-pw");
        Assert.Null(user.PasswordChangedAt);

        var before = DateTime.UtcNow.AddSeconds(-1);
        await Auth().ChangePasswordAsync(user.Id, "old-pw", "new-pw");

        var reloaded = await Db.Users.AsNoTracking().FirstAsync(u => u.Id == user.Id);
        Assert.NotNull(reloaded.PasswordChangedAt);
        Assert.True(reloaded.PasswordChangedAt > before);
    }

    [Fact]
    public async Task ResetPassword_revokes_all_sessions_with_no_survivor()
    {
        var user = SeedUser("old-pw");
        var auth = Auth();

        var session1 = (await auth.CreateTokenPairAsync(user))!;
        var session2 = (await auth.CreateTokenPairAsync(user))!;

        var userService = new UserService(Db, TestEmail());
        var result = await userService.ResetPasswordAsync(user.Id, "Temp-Pass-123!");

        Assert.Null(result.Error);

        // All sessions are dead.
        Assert.Null(await auth.RefreshAsync(session1.RefreshToken));
        Assert.Null(await auth.RefreshAsync(session2.RefreshToken));

        // PasswordChangedAt is set.
        var reloaded = await Db.Users.AsNoTracking().FirstAsync(u => u.Id == user.Id);
        Assert.NotNull(reloaded.PasswordChangedAt);
    }

    // ----- What sign-in checks (#267) -----

    [Fact]
    public async Task A_password_is_checked_for_an_unknown_email_too_so_the_time_does_not_give_it_away()
    {
        var user = Data.AddUser(Roles.Recruiter);
        var hashes = new List<string>();
        var auth = new AuthService(Db, new ConfigurationBuilder().Build(), TestEmail(), (_, hash) => { hashes.Add(hash); return true; });

        Assert.Equal(LoginStatus.InvalidCredentials, (await auth.CheckLoginAsync("nobody@test.local", "x")).Status); // even when it "matches"
        Assert.Equal(LoginStatus.Success, (await auth.CheckLoginAsync(user.Email.ToUpperInvariant(), "x")).Status);

        Assert.Equal(user.PasswordHash, hashes[1]);
        // The same work: as many iterations and as long a hash as a real one.
        Assert.Equal(PasswordHasher.Hash("y").Split('.')[0], hashes[0].Split('.')[0]);
        Assert.Equal(PasswordHasher.Hash("y").Length, hashes[0].Length);
    }

    [Fact]
    public async Task A_lookalike_the_database_would_accept_is_not_the_account()
    {
        var user = Data.AddUser(Roles.Recruiter);
        user.Email = $"jane-{Guid.NewGuid():N}@test.local";
        Db.SaveChanges();
        var auth = new AuthService(Db, new ConfigurationBuilder().Build(), TestEmail(), (_, _) => true);

        Assert.True(Db.Users.Any(u => u.Email == user.Email.Replace("jane", "jan\u00e9"))); // MySQL does match it
        Assert.Equal(LoginStatus.InvalidCredentials, (await auth.CheckLoginAsync(user.Email.Replace("jane", "jan\u00e9"), "x")).Status);
        Assert.Equal(LoginStatus.Success, (await auth.CheckLoginAsync(user.Email, "x")).Status);
    }
}
