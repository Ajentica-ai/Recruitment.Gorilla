using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Internal;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Recruitment.Gorilla.API.DTOs;
using Recruitment.Gorilla.API.Models;
using Recruitment.Gorilla.API.Services;
using Recruitment.Gorilla.Tests.Infrastructure;

namespace Recruitment.Gorilla.Tests;

/// <summary>
/// The employee lookup (#157): caching, the pause after a failure, the stamp on a saved referral, and the settings. The
/// directory itself is <see cref="FakeDirectory"/>; GorillaHR has not built theirs yet.
/// </summary>
public class EmployeeDirectoryTests(MySqlDatabaseFixture fixture) : DbTestBase(fixture)
{
    private sealed class FakeDirectory : IHrDirectoryTransport
    {
        public int Calls;
        public DirectoryResult Answer = new(DirectoryOutcome.Ok, [Nusrat]);
        public static readonly DirectoryEmployee Nusrat = new("AJ-1", "Nusrat Jahan", "nusrat@ajentica.ai", "Engineer", "Eng", "active");
        public Task<DirectoryResult> SearchAsync(string query, int limit, HrDirectoryOptions options) => Reply();
        public Task<DirectoryResult> GetAsync(string employeeId, HrDirectoryOptions options) => Reply();
        private Task<DirectoryResult> Reply() { Calls++; return Task.FromResult(Answer); }
        public void Fail(DirectoryOutcome outcome, TimeSpan? retryAfter = null) => Answer = DirectoryResult.Failed(outcome, retryAfter);
    }

    private sealed class FixedSettings(HrDirectoryOptions? options) : IHrDirectorySettingsResolver
    {
        public Task<HrDirectoryOptions?> ResolveAsync(bool evenIfDisabled = false) => Task.FromResult(options);
    }

    private sealed class Clock : ISystemClock { public DateTimeOffset UtcNow { get; set; } = DateTimeOffset.UtcNow; }

    private readonly FakeDirectory _directory = new();
    private readonly Clock _clock = new();
    private MemoryCache? _cache;

    private EmployeeDirectoryService Service(bool configured = true) => new(
        new FixedSettings(configured ? new HrDirectoryOptions { BaseUrl = "https://hr.test", ApiKey = "k" } : null), _directory,
        _cache ??= new MemoryCache(new MemoryCacheOptions { Clock = _clock }), NullLogger<EmployeeDirectoryService>.Instance);

    // ----- Lookup -----

    [Fact]
    public async Task Without_a_directory_nothing_is_asked()
    {
        var result = await Service(configured: false).SearchAsync("nusrat", 10);
        Assert.Equal((false, "not_configured"), (result.Available, result.Reason));
        Assert.Equal(0, _directory.Calls);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" n ")]
    [InlineData("0123456789012345678901234567890123456789012345678901234567890123456789")]
    public async Task A_query_outside_the_contract_is_answered_here(string? q)
    {
        Assert.Equal("invalid_query", (await Service().SearchAsync(q, 10)).Reason);
        Assert.Equal(0, _directory.Calls);
    }

    [Fact]
    public async Task The_same_search_is_asked_once_a_minute_however_it_is_typed()
    {
        await Service().SearchAsync("Nusrat  Jahan", 10);
        var again = await Service().SearchAsync(" nusrat jahan ", 10);
        Assert.Equal("AJ-1", Assert.Single(again.Items).EmployeeId);
        Assert.Equal(1, _directory.Calls);

        _clock.UtcNow += TimeSpan.FromSeconds(61);
        await Service().SearchAsync("nusrat jahan", 10);
        Assert.Equal(2, _directory.Calls);
    }

    [Theory]
    [InlineData(DirectoryOutcome.Unavailable)]
    [InlineData(DirectoryOutcome.InvalidKey)]
    [InlineData(DirectoryOutcome.ForbiddenScope)]
    [InlineData(DirectoryOutcome.RateLimited)]
    public async Task After_a_failure_nothing_is_asked_for_30_seconds(DirectoryOutcome outcome)
    {
        _directory.Fail(outcome);
        Assert.Equal("unavailable", (await Service().SearchAsync("nus", 10)).Reason);
        Assert.Equal("unavailable", (await Service().SearchAsync("other", 10)).Reason);
        Assert.Equal("unavailable", (await Service().GetAsync("AJ-1")).Reason);
        Assert.Equal(1, _directory.Calls);

        _clock.UtcNow += TimeSpan.FromSeconds(31);
        _directory.Answer = new(DirectoryOutcome.Ok, [FakeDirectory.Nusrat]);
        Assert.True((await Service().SearchAsync("nus", 10)).Available);
    }

    [Fact]
    public async Task A_longer_retry_after_is_respected_and_cached_answers_survive_an_outage()
    {
        await Service().GetAsync("AJ-1");
        _directory.Fail(DirectoryOutcome.RateLimited, TimeSpan.FromMinutes(2));
        await Service().SearchAsync("nus", 10);
        _clock.UtcNow += TimeSpan.FromSeconds(60);
        await Service().SearchAsync("nus", 10);
        Assert.Equal(2, _directory.Calls);
        Assert.Single((await Service().GetAsync("AJ-1")).Items);
    }

    [Fact]
    public async Task An_unknown_id_is_an_answer_not_an_outage_and_a_leaver_still_resolves()
    {
        _directory.Fail(DirectoryOutcome.NotFound);
        var missing = await Service().GetAsync("AJ-9");
        Assert.True(missing.Available);
        Assert.Empty(missing.Items);

        _directory.Answer = new(DirectoryOutcome.Ok, [FakeDirectory.Nusrat with { Status = "inactive" }]);
        Assert.False(Assert.Single((await Service().GetAsync("AJ-1")).Items).IsActive);
        Assert.Equal("invalid_query", (await Service().GetAsync("..")).Reason);
    }

    // ----- The stamp on a saved referral -----

    [Theory]
    [InlineData("AJ-1", "NUSRAT@ajentica.ai", DirectoryOutcome.Ok, ReferenceSources.Directory)]
    [InlineData("AJ-1", "someone@else.com", DirectoryOutcome.Ok, ReferenceSources.DirectoryUnverified)]
    [InlineData("AJ-1", "nusrat@ajentica.ai", DirectoryOutcome.Unavailable, ReferenceSources.DirectoryUnverified)]
    [InlineData("AJ-1", "nusrat@ajentica.ai", DirectoryOutcome.RateLimited, ReferenceSources.DirectoryUnverified)]
    [InlineData("AJ-1", "nusrat@ajentica.ai", DirectoryOutcome.NotFound, ReferenceSources.Manual)]
    [InlineData("AJ-1", "nusrat@ajentica.ai", DirectoryOutcome.Purged, ReferenceSources.Manual)]
    [InlineData(" ", "nusrat@ajentica.ai", DirectoryOutcome.Ok, ReferenceSources.Manual)]
    public async Task The_stamp_follows_what_the_directory_says(string id, string email, DirectoryOutcome outcome, string expected)
    {
        if (outcome != DirectoryOutcome.Ok) _directory.Fail(outcome);
        Assert.Equal(expected, await Service().VerifyAsync(id, email));
    }

    [Fact]
    public async Task An_edit_that_leaves_the_referrer_alone_keeps_its_stamp_even_while_the_directory_is_down()
    {
        var candidate = Data.AddCandidate();
        CandidateService With(EmployeeDirectoryService directory) =>
            new(Db, new TestWebHostEnvironment(), Notifications(), TestConfig(), PanelAutoShare(), directory);
        async Task<string?> Save(EmployeeDirectoryService directory, bool referred, string? id, string? phone = null)
        {
            var (updated, error) = await With(directory).UpdateAsync(candidate.Id, new UpdateCandidateDto(
                candidate.FullName, candidate.Email, phone, null, "3 Years", null, null, null, null, null, null,
                referred, referred ? "Nusrat Jahan" : null, referred ? "nusrat@ajentica.ai" : null, id, null, null));
            Assert.Null(error);
            return updated!.ReferenceSource;
        }

        Assert.Equal(ReferenceSources.Directory, await Save(Service(), true, "AJ-1"));
        _clock.UtcNow += TimeSpan.FromHours(1);
        _directory.Fail(DirectoryOutcome.Unavailable);
        Assert.Equal(ReferenceSources.Directory, await Save(Service(), true, "AJ-1", phone: "123"));
        Assert.Equal(ReferenceSources.DirectoryUnverified, await Save(Service(), true, "AJ-2")); // saved all the same
        Assert.Null(await Save(Service(), false, null));
    }

    // ----- Settings -----

    private static SecretProtector Protector() => new(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["Encryption:Key"] = "test-encryption-key-32-characters!" }).Build());

    private static TestWebHostEnvironment Env(bool development) => new() { EnvironmentName = development ? "Development" : "Production" };

    private HrDirectorySettingsService Settings(bool development = false) =>
        new(Db, Protector(), Options.Create(new HrDirectoryOptions()), Env(development), Audit());

    private HrDirectorySettingsResolver Resolver(bool development = false, HrDirectoryOptions? fallback = null) =>
        new(Db, Protector(), Options.Create(fallback ?? new HrDirectoryOptions()), Env(development), NullLogger<HrDirectorySettingsResolver>.Instance);

    [Theory]
    [InlineData("https://hr.example.com", false, true)]
    [InlineData("http://hr.example.com", false, false)]
    [InlineData("http://hr.example.com", true, false)]
    [InlineData("http://localhost:9000", false, false)]
    [InlineData("http://localhost:9000", true, true)]
    [InlineData("http://localhost.evil.com", true, false)]
    [InlineData("https://user:pw@hr.example.com", true, false)]
    [InlineData("https://hr.example.com?x=1", true, false)]
    [InlineData("ftp://hr.example.com", true, false)]
    [InlineData("hr.example.com", true, false)]
    public void Only_https_is_accepted_except_this_machine_in_development(string url, bool development, bool allowed) =>
        Assert.Equal(allowed, HrDirectorySettingsResolver.IsAllowedUrl(url, development));

    [Fact]
    public async Task The_key_is_encrypted_never_returned_and_tied_to_its_address()
    {
        Assert.NotNull(await Settings().SaveAsync(new(true, "https://hr.test", null), null)); // on, but no key
        Assert.Null(await Settings().SaveAsync(new(true, "https://hr.test", "secret-key"), null));

        var row = await Db.HrDirectorySettings.AsNoTracking().SingleAsync();
        Assert.DoesNotContain("secret-key", row.ApiKeyEncrypted);
        var dto = await Settings().GetAsync();
        Assert.True(dto.ApiKeySet);
        Assert.DoesNotContain("secret-key", System.Text.Json.JsonSerializer.Serialize(dto));
        Assert.Equal("secret-key", (await Resolver().ResolveAsync())!.ApiKey);

        Assert.Contains("again", await Settings().SaveAsync(new(true, "https://other.test", null), null));
        Assert.Contains("again", await Settings().SaveAsync(new(true, "https://hr.test:8443", null), null));
        Assert.Null(await Settings().SaveAsync(new(true, "https://hr.test/v2", null), null)); // same host: the key is kept
        Assert.Equal("secret-key", (await Resolver().ResolveAsync())!.ApiKey);
    }

    [Fact]
    public async Task Off_is_off_even_with_a_config_fallback_and_the_test_button_still_works()
    {
        var fallback = new HrDirectoryOptions { BaseUrl = "https://config.test", ApiKey = "c" };
        Assert.Equal("https://config.test", (await Resolver(fallback: fallback).ResolveAsync())!.BaseUrl);

        Assert.Null(await Settings().SaveAsync(new(false, "https://hr.test", "k"), null));
        Assert.Null(await Resolver(fallback: fallback).ResolveAsync());
        Assert.Equal("https://hr.test", (await Resolver().ResolveAsync(evenIfDisabled: true))!.BaseUrl);
    }

    [Fact]
    public async Task A_local_http_address_saved_in_development_is_ignored_elsewhere()
    {
        Assert.Null(await Settings(development: true).SaveAsync(new(true, "http://localhost:9000", "k"), null));
        Assert.NotNull(await Resolver(development: true).ResolveAsync());
        Assert.Null(await Resolver().ResolveAsync());
    }
}
