using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Recruitment.Gorilla.API.Auth;
using Recruitment.Gorilla.Tests.Infrastructure;

namespace Recruitment.Gorilla.Tests;

/// <summary>
/// Maintenance mode over the real pipeline: writes are refused for every role, reads and the session keep working, and
/// only an admin can switch it. The API is shared by the collection, so each test switches it off again.
/// </summary>
[Collection(ApiCollection.Name)]
public class MaintenanceModeTests(ApiFixture fx) : IAsyncLifetime
{
    private const string Url = "/api/maintenance";

    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync() => fx.WithDbAsync(db => db.MaintenanceSettings.ExecuteDeleteAsync());

    private async Task SwitchAsync(bool enabled)
    {
        var resp = await fx.SendAsync(HttpMethod.Put, Url, await fx.LoginAsync(fx.AdminEmail), new { enabled });
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
    }

    private async Task<bool> IsOnAsync()
    {
        var resp = await fx.SendAsync(HttpMethod.Get, Url, await fx.LoginAsync(fx.InterviewerEmail));
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("enabled").GetBoolean();
    }

    [Fact]
    public async Task Is_off_until_switched_on_and_every_role_can_read_it()
    {
        Assert.False(await IsOnAsync());
        await SwitchAsync(true);
        Assert.True(await IsOnAsync());
        await SwitchAsync(false);
        Assert.False(await IsOnAsync());
    }

    [Theory]
    [InlineData(Roles.SuperAdmin, HttpStatusCode.OK)]
    [InlineData(Roles.Admin, HttpStatusCode.OK)]
    [InlineData(Roles.Recruiter, HttpStatusCode.Forbidden)]
    [InlineData(Roles.Interviewer, HttpStatusCode.Forbidden)]
    public async Task Only_an_admin_can_switch_it(string role, HttpStatusCode expected)
    {
        var (email, _) = await fx.NewActiveUserAsync(role);
        var resp = await fx.SendAsync(HttpMethod.Put, Url, await fx.LoginAsync(email), new { enabled = true });
        Assert.Equal(expected, resp.StatusCode);
    }

    [Fact]
    public async Task Anonymous_callers_can_neither_read_nor_switch_it()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await fx.SendAsync(HttpMethod.Get, Url, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await fx.SendAsync(HttpMethod.Put, Url, null, new { enabled = true })).StatusCode);
    }

    [Fact]
    public async Task A_body_without_the_state_is_refused_instead_of_switching_it_off()
    {
        await SwitchAsync(true);
        var resp = await fx.SendAsync(HttpMethod.Put, Url, await fx.LoginAsync(fx.AdminEmail), new { });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        Assert.True(await IsOnAsync());
    }

    [Theory]
    [InlineData("POST", "/api/config/skills")]
    [InlineData("PUT", "/api/config/skills/1")]
    [InlineData("DELETE", "/api/config/skills/1")]
    [InlineData("POST", "/api/notifications/read-all")]
    [InlineData("POST", "/api/auth/change-password")]
    public async Task A_write_is_refused_even_for_a_super_admin(string method, string url)
    {
        await SwitchAsync(true);
        var resp = await fx.SendAsync(new HttpMethod(method), url, await fx.LoginAsync(fx.SuperAdminEmail), new { name = "x" });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, resp.StatusCode);
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        Assert.Equal("maintenance", doc.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task An_upload_is_refused_and_stores_no_file()
    {
        await SwitchAsync(true);
        var before = fx.UploadedFileNames();
        using var form = new MultipartFormDataContent { { new ByteArrayContent(ApiFixture.MinimalPdf("Jane Doe")), "file", "cv.pdf" } };
        var resp = await fx.SendMultipartAsync("/api/cvupload", await fx.LoginAsync(fx.AdminEmail), form);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, resp.StatusCode);
        Assert.Equal(before, fx.UploadedFileNames());
    }

    [Fact]
    public async Task A_refused_delete_deletes_nothing_and_works_again_afterwards()
    {
        var id = await fx.NewCandidateAsync(fx.AdminId);
        var token = await fx.LoginAsync(fx.AdminEmail);
        await SwitchAsync(true);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await fx.SendAsync(HttpMethod.Delete, $"/api/candidates/{id}", token)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await fx.SendAsync(HttpMethod.Get, $"/api/candidates/{id}", token)).StatusCode);

        await SwitchAsync(false);
        Assert.Equal(HttpStatusCode.NoContent, (await fx.SendAsync(HttpMethod.Delete, $"/api/candidates/{id}", token)).StatusCode);
    }

    [Fact]
    public async Task Who_may_not_write_still_gets_the_usual_refusal()
    {
        await SwitchAsync(true);
        var token = await fx.LoginAsync(fx.InterviewerEmail);
        Assert.Equal(HttpStatusCode.Forbidden, (await fx.SendAsync(HttpMethod.Delete, "/api/candidates/1", token)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await fx.SendAsync(HttpMethod.Delete, "/api/candidates/1", null)).StatusCode);
    }

    [Fact]
    public async Task Signing_in_and_out_keeps_working()
    {
        await SwitchAsync(true);
        var token = await fx.LoginAsync(fx.RecruiterEmail);
        Assert.Equal(HttpStatusCode.OK, (await fx.SendAsync(HttpMethod.Get, "/api/candidates", token)).StatusCode);
        // No cookie: the endpoint itself answers, not the maintenance refusal.
        Assert.Equal(HttpStatusCode.Unauthorized, (await fx.SendAsync(HttpMethod.Post, "/api/auth/refresh", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await fx.SendAsync(HttpMethod.Post, "/api/auth/logout", token)).StatusCode);
    }

    [Fact]
    public async Task A_forced_password_change_can_still_be_completed()
    {
        await SwitchAsync(true);
        var (email, _) = await fx.NewMustChangePasswordUserAsync();
        var resp = await fx.SendAsync(HttpMethod.Post, "/api/auth/change-password", await fx.LoginAsync(email),
            new { currentPassword = ApiFixture.Password, newPassword = "Br4nd-New-Pass!" });
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
    }

    [Fact]
    public async Task A_calculation_that_saves_nothing_keeps_working()
    {
        await SwitchAsync(true);
        var resp = await fx.SendAsync(HttpMethod.Post, "/api/candidate-drafts/estimate-experience",
            await fx.LoginAsync(fx.AdminEmail), new { experiences = Array.Empty<object>() });
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
    }

    [Fact]
    public async Task Each_switch_is_audited()
    {
        await SwitchAsync(true);
        Assert.Equal("Turned maintenance mode on", await fx.LatestAuditSummaryAsync("System.MaintenanceOn"));
        await SwitchAsync(false);
        Assert.Equal("Turned maintenance mode off", await fx.LatestAuditSummaryAsync("System.MaintenanceOff"));
    }
}
