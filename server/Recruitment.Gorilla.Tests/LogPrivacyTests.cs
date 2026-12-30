using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Recruitment.Gorilla.API.Services;
using Recruitment.Gorilla.API.Services.Background;
using Recruitment.Gorilla.Tests.Infrastructure;

namespace Recruitment.Gorilla.Tests;

/// <summary>Names, addresses and CV file names stay out of the log files, and old files are deleted (#280).</summary>
public class LogPrivacyTests
{
    [Theory]
    [InlineData("jane.doe@example.com", "j***@example.com")]
    [InlineData("j@x.co", "j***@x.co")]
    [InlineData("not an email", "***")]
    [InlineData("@x.co", "***")]
    [InlineData(null, "***")]
    public void An_address_is_masked(string? email, string expected) => Assert.Equal(expected, LogPrivacy.MaskEmail(email));

    [Fact]
    public void The_real_log_configuration_masks_addresses_in_the_message_and_the_exception()
    {
        var folder = Directory.CreateTempSubdirectory("rg-log").FullName;
        var repository = log4net.LogManager.CreateRepository(Guid.NewGuid().ToString());
        try
        {
            var config = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "log4net.config")).Replace("%env{RG_LOG_DIR}", folder);
            log4net.Config.XmlConfigurator.Configure(repository, new MemoryStream(Encoding.UTF8.GetBytes(config)));

            log4net.LogManager.GetLogger(repository.Name, "Recruitment.Gorilla.Test")
                .Error("Sending to jane.doe@example.com failed", new InvalidOperationException("550 <jane.doe@example.com> unknown user"));
            repository.Shutdown();

            var written = File.ReadAllText(Path.Combine(folder, "recruitment-gorilla.log"));
            Assert.Contains("Sending to j***@example.com failed", written);
            Assert.Contains("550 <j***@example.com> unknown user", written);
            Assert.DoesNotContain("jane.doe", written);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Theory]
    [InlineData(null, new[] { "other.log2026-01-01", "recruitment-gorilla.log", "recruitment-gorilla.log2026-12-20" })]
    [InlineData("0", new[] { "other.log2026-01-01", "recruitment-gorilla.log", "recruitment-gorilla.log2026-10-01", "recruitment-gorilla.log2026-10-01.1", "recruitment-gorilla.log2026-12-20" })]
    public void Only_rolled_files_past_the_retention_are_deleted(string? days, string[] left)
    {
        var root = Directory.CreateTempSubdirectory("rg-log").FullName;
        var logs = Directory.CreateDirectory(Path.Combine(root, "Logs")).FullName;
        var now = new DateTime(2026, 12, 30, 0, 0, 0, DateTimeKind.Utc);
        try
        {
            foreach (var (name, age) in new[]
                     {
                         ("recruitment-gorilla.log", 90), ("recruitment-gorilla.log2026-10-01", 90), ("recruitment-gorilla.log2026-10-01.1", 90),
                         ("recruitment-gorilla.log2026-12-20", 10), ("other.log2026-01-01", 300),
                     })
            {
                File.WriteAllText(Path.Combine(logs, name), "x");
                File.SetLastWriteTimeUtc(Path.Combine(logs, name), now.AddDays(-age));
            }
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Logs:RetentionDays"] = days }).Build();

            new LogFilePurge(new TestWebHostEnvironment { ContentRootPath = root }, config, NullLogger<LogFilePurge>.Instance).Run(now);

            Assert.Equal(left, Directory.GetFiles(logs).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}

[Collection(MySqlCollection.Name)]
public class SlackLogPrivacyTests(MySqlDatabaseFixture fixture) : DbTestBase(fixture)
{
    private sealed class CapturingTransport : ISlackTransport
    {
        public string? LookedUp;
        public Task<JsonElement> CallAsync(string token, string method, IReadOnlyDictionary<string, string> form, CancellationToken ct = default)
        {
            if (form.TryGetValue("email", out var email)) LookedUp = email;
            return Task.FromResult(JsonDocument.Parse("""{"ok":true,"user":{"id":"U1"},"channel":{"id":"D1"}}""").RootElement);
        }
    }

    private sealed class Lines : ILogger<SlackQueueWorker>
    {
        public readonly System.Collections.Concurrent.ConcurrentQueue<string> All = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<TState>(LogLevel l, EventId id, TState state, Exception? ex, Func<TState, Exception?, string> f) => All.Enqueue(f(state, ex));
    }

    [Fact]
    public async Task A_slack_message_goes_to_the_real_address_and_the_log_gets_the_masked_one()
    {
        var transport = new CapturingTransport();
        var services = new ServiceCollection().AddScoped(_ => TestSlack(transport, new FakeSlackSettingsResolver("xoxb-1"))).BuildServiceProvider();
        var queue = new SlackQueue();
        var log = new Lines();
        var worker = new SlackQueueWorker(queue, services.GetRequiredService<IServiceScopeFactory>(), log);
        await worker.StartAsync(CancellationToken.None);
        await queue.QueueAsync(new SlackJob("jane.doe@example.com", "hi"));
        for (var i = 0; i < 50 && log.All.Count < 1; i++) await Task.Delay(50);
        await worker.StopAsync(CancellationToken.None);

        Assert.Equal("jane.doe@example.com", transport.LookedUp);
        Assert.Contains(log.All, l => l.Contains("j***@example.com"));
        Assert.DoesNotContain(log.All, l => l.Contains("jane.doe"));
    }
}

[Collection(ApiCollection.Name)]
public class LogPrivacyApiTests(ApiFixture fx)
{
    [Fact]
    public async Task Signing_in_creating_candidates_and_uploading_log_no_personal_data()
    {
        var (client, lines, host) = fx.ClientWithLog();
        using var _ = host;

        await client.PostAsJsonAsync("/api/auth/login", new { email = "wrong.person@example.com", password = "nope" });
        var login = await client.PostAsJsonAsync("/api/auth/login", new { email = fx.AdminEmail, password = ApiFixture.Password });
        var token = JsonDocument.Parse(await login.Content.ReadAsStringAsync()).RootElement.GetProperty("token").GetString();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var form = new MultipartFormDataContent
        {
            { new ByteArrayContent(ApiFixture.MinimalPdf($"{Guid.NewGuid()}")), "file", "Zelda_Secretname.pdf" },
            { new StringContent(fx.RoleId.ToString()), "roleAppliedOptionId" },
        };
        var upload = await client.PostAsync("/api/cvupload", form);
        var stored = JsonDocument.Parse(await upload.Content.ReadAsStringAsync()).RootElement.GetProperty("storedFileName").GetString()!;
        fx.DeleteStoredUpload(stored);
        await client.PostAsync("/api/cvupload", new MultipartFormDataContent { { new ByteArrayContent([1]), "file", "Zelda_Secretname.exe" } });

        object Candidate(string file) => new
        {
            fullName = "Zelda Secretname", email = "zelda.secretname@example.com", relevantExperience = "1 Year", roleAppliedOptionId = fx.RoleId,
            storedFileName = file, originalFileName = "Zelda_Secretname.pdf", fileType = "PDF", initialStatus = "Uploaded",
        };
        Assert.Equal(System.Net.HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/candidates", Candidate(stored))).StatusCode);
        var (_, second) = await fx.NewPendingDraftAsync(fx.AdminId);
        Assert.Equal(System.Net.HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/candidates", Candidate(second))).StatusCode);

        // The events are there, without the people in them.
        foreach (var expected in new[] { "Failed login attempt", "logged in", "Rejected file 0", "Created CandidateDraft", "Created candidate", "Candidate not created" })
            Assert.Contains(lines, l => l.Contains(expected));
        foreach (var personal in new[] { "wrong.person", fx.AdminEmail, "Secretname", "secretname" })
            Assert.DoesNotContain(lines, l => l.Contains(personal));
    }
}
