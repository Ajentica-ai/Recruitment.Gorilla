using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Recruitment.Gorilla.API.Auth;
using Recruitment.Gorilla.API.Services;
using Recruitment.Gorilla.Tests.Infrastructure;

namespace Recruitment.Gorilla.Tests;

/// <summary>A new password ends everything the old one opened: access tokens at once, not when they run out.</summary>
[Collection(ApiCollection.Name)]
public class PasswordChangeEndsSessionsApiTests(ApiFixture fx)
{
    private const string Temporary = "Temporary@1", First = "First@Pass1", Second = "Second@Pass2";

    private async Task<HttpStatusCode> UseAsync(string token) =>
        (await fx.SendAsync(HttpMethod.Get, "/api/notifications", token)).StatusCode;

    private async Task<string> ChangeAsync(string token, string from, string to)
    {
        var resp = await fx.SendAsync(HttpMethod.Post, "/api/auth/change-password", token, new { currentPassword = from, newPassword = to });
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        return JsonDocument.Parse(await resp.Content.ReadAsStringAsync()).RootElement.GetProperty("token").GetString()!;
    }

    /// <summary>A new user who has already replaced the temporary password with <see cref="First"/>.</summary>
    private async Task<(int Id, string Email, string Token)> NewUserAsync()
    {
        var email = $"{Guid.NewGuid():N}@test.local";
        var resp = await fx.SendAsync(HttpMethod.Post, "/api/users", await fx.LoginAsync(fx.SuperAdminEmail),
            new { name = "Pat Example", email, roles = new[] { Roles.Interviewer }, temporaryPassword = Temporary });
        Assert.True(resp.IsSuccessStatusCode);
        var id = JsonDocument.Parse(await resp.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetInt32();
        return (id, email, await ChangeAsync(await fx.LoginAsync(email, Temporary), Temporary, First));
    }

    [Fact]
    public async Task Changing_the_password_ends_older_access_tokens_at_once_and_the_new_one_works()
    {
        var (_, email, token) = await NewUserAsync();
        var elsewhere = await fx.LoginAsync(email, First);
        Assert.Equal(HttpStatusCode.OK, await UseAsync(elsewhere));

        var fresh = await ChangeAsync(token, First, Second);

        Assert.Equal(HttpStatusCode.Unauthorized, await UseAsync(elsewhere));
        Assert.Equal(HttpStatusCode.Unauthorized, await UseAsync(token));
        Assert.Equal(HttpStatusCode.OK, await UseAsync(fresh));
        Assert.Equal(HttpStatusCode.OK, await UseAsync(await fx.LoginAsync(email, Second)));
    }

    [Fact]
    public async Task A_reset_by_an_admin_ends_them_too()
    {
        var (id, email, token) = await NewUserAsync();
        Assert.Equal(HttpStatusCode.OK, await UseAsync(token));

        var reset = await fx.SendAsync(HttpMethod.Post, $"/api/users/{id}/reset-password",
            await fx.LoginAsync(fx.SuperAdminEmail), new { temporaryPassword = Temporary });

        Assert.True(reset.IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, await UseAsync(token));
        await fx.LoginAsync(email, Temporary);
    }

    [Fact]
    public async Task A_sign_in_with_the_old_password_during_the_change_leaves_no_session()
    {
        using var client = fx.ClientWithoutCookies();
        var (_, email, token) = await NewUserAsync();
        var (from, to) = (First, Second);
        for (var round = 0; round < 8; round++)
        {
            var oldPassword = from;
            var signIns = Enumerable.Range(0, 4).Select(async i =>
            {
                await Task.Delay(i * 15);
                return await client.PostAsJsonAsync("/api/auth/login", new { email, password = oldPassword });
            }).ToList();
            token = await ChangeAsync(token, from, to);

            foreach (var signIn in await Task.WhenAll(signIns))
            {
                if (!signIn.IsSuccessStatusCode) continue;
                var refresh = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
                refresh.Headers.Add("Cookie", signIn.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("rg_refresh=")).Split(';')[0]);
                Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(refresh)).StatusCode);
            }
            // Clears the failed attempts, which would otherwise pause sign-in for this email.
            await fx.LoginAsync(email, to);
            (from, to) = (to, from);
        }
    }
}

public class PasswordResetSaveTests(MySqlDatabaseFixture fixture) : DbTestBase(fixture)
{
    /// <summary>The reset used to be saved only by queueing its email.</summary>
    [Fact]
    public async Task A_reset_is_saved_even_when_no_email_can_be_queued()
    {
        var user = Data.AddUser(Roles.Recruiter);
        user.Email = "";
        await Db.SaveChangesAsync();

        await new UserService(Db, TestEmail()).ResetPasswordAsync(user.Id, "Temp-Pass-123!");

        var hash = await Db.Users.AsNoTracking().Where(u => u.Id == user.Id).Select(u => u.PasswordHash).SingleAsync();
        Assert.True(PasswordHasher.Verify("Temp-Pass-123!", hash));
    }
}
