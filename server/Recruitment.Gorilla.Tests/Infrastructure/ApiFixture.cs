using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Recruitment.Gorilla.API.Auth;
using Recruitment.Gorilla.API.Data;
using Recruitment.Gorilla.API.Models;
using Recruitment.Gorilla.API.Services;

namespace Recruitment.Gorilla.Tests.Infrastructure;

/// <summary>
/// One booted API + throwaway MySQL database for the whole integration run, seeded with one user per
/// role (+ a role and a candidate). Exposes an <see cref="HttpClient"/>, a login helper that returns a
/// bearer token, and small row builders for per-test throwaway data. Dropped on dispose.
/// </summary>
public sealed class ApiFixture : IAsyncLifetime
{
    public const string Password = "Test@Pass123";

    private ApiFactory _factory = null!;
    public HttpClient Client { get; private set; } = null!;

    public string DatabaseName { get; } = $"RG_ITest_{Guid.NewGuid():N}";

    public string SuperAdminEmail { get; private set; } = "";
    public string AdminEmail { get; private set; } = "";
    public string RecruiterEmail { get; private set; } = "";
    public string InterviewerEmail { get; private set; } = "";
    public int AdminId { get; private set; }
    public int RecruiterId { get; private set; }
    public int InterviewerId { get; private set; }
    public int RoleId { get; private set; }
    public int CandidateId { get; private set; }

    public async Task InitializeAsync()
    {
        _factory = new ApiFactory(TestConnection.ForDatabase(DatabaseName));
        Client = _factory.CreateClient(); // boots the host → Program.Migrate() creates + migrates the DB

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var sa = SeedUser(db, Roles.SuperAdmin);
        var admin = SeedUser(db, Roles.Admin);
        var recruiter = SeedUser(db, Roles.Recruiter);
        var interviewer = SeedUser(db, Roles.Interviewer);
        await db.SaveChangesAsync();

        SuperAdminEmail = sa.Email;
        AdminEmail = admin.Email;
        RecruiterEmail = recruiter.Email;
        InterviewerEmail = interviewer.Email;
        AdminId = admin.Id;
        RecruiterId = recruiter.Id;
        InterviewerId = interviewer.Id;

        var role = new RoleAppliedOption
        {
            Name = $"Role-{Guid.NewGuid():N}", SortOrder = 1, IsActive = true,
            EndDate = DateTime.UtcNow.AddDays(30),
        };
        db.RoleAppliedOptions.Add(role);

        db.AuditLogs.Add(new AuditLog
        {
            Timestamp = DateTime.UtcNow,
            ActorUserId = admin.Id,
            ActorName = admin.Name,
            Action = "System.Init",
            Summary = "Seeded initial test audit log",
        });

        await db.SaveChangesAsync();
        RoleId = role.Id;

        CandidateId = await NewCandidateAsync(admin.Id);
    }

    public async Task DisposeAsync()
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Database.EnsureDeletedAsync();
        }
        Client.Dispose();
        await _factory.DisposeAsync();
    }

    private static User SeedUser(AppDbContext db, string role)
    {
        var user = new User
        {
            Name = $"{role}-{Guid.NewGuid():N}",
            Email = $"{role.ToLowerInvariant()}-{Guid.NewGuid():N}@test.local",
            PasswordHash = PasswordHasher.Hash(Password),
            MustChangePassword = false,
            IsActive = true,
            Roles = [new UserRole { Role = role }],
        };
        db.Users.Add(user);
        return user;
    }

    /// <summary>Inserts a candidate (committed — the whole DB is dropped at teardown) and returns its id.</summary>
    public async Task<int> NewCandidateAsync(int ownerUserId, int? roleId = null, string? email = null, string? batchId = null, string? batchName = null, string status = "Uploaded")
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var candidate = new Candidate
        {
            FullName = $"Cand-{Guid.NewGuid():N}",
            Email = email ?? $"{Guid.NewGuid():N}@test.local",
            RelevantExperience = "3 Years",
            OwnerUserId = ownerUserId,
            RoleAppliedOptionId = roleId,
            BatchId = batchId,
            BatchName = batchName,
            CurrentStatus = status,
        };
        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();
        return candidate.Id;
    }

    /// <summary>Inserts a candidate with one CV file holding <paramref name="cvText"/> as its extracted text (#14).</summary>
    public async Task<int> NewCandidateWithCvAsync(int ownerUserId, string? cvText, string? skills = null, string? summary = null)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var candidate = new Candidate
        {
            FullName = "Search Person", Email = $"{Guid.NewGuid():N}@test.local", OwnerUserId = ownerUserId,
            Skills = skills, Summary = summary,
            CVFiles = [new CVFile { OriginalFileName = "cv.pdf", StoredFileName = $"{Guid.NewGuid()}.pdf", FileType = "PDF", RawText = cvText }],
        };
        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();
        return candidate.Id;
    }

    public async Task<int> CvFileIdAsync(int candidateId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.CVFiles.Where(f => f.CandidateId == candidateId).Select(f => f.Id).SingleAsync();
    }

    /// <summary>
    /// Inserts a pending CV draft uploaded by <paramref name="uploaderUserId"/> under a server-style
    /// stored name, and returns that name. No file is written; nothing here reads it from disk.
    /// </summary>
    public async Task<string> NewDraftAsync(int uploaderUserId, string fileType = "PDF", long fileSizeBytes = 2048)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var extension = fileType == "PDF" ? ".pdf" : ".docx";
        var draft = new CandidateDraft
        {
            OriginalFileName = $"cv{extension}",
            StoredFileName = $"{Guid.NewGuid()}{extension}",
            FileType = fileType,
            FileSizeBytes = fileSizeBytes,
            UploadedByUserId = uploaderUserId,
        };
        db.CandidateDrafts.Add(draft);
        await db.SaveChangesAsync();
        return draft.StoredFileName;
    }

    /// <summary>Like <see cref="NewDraftAsync"/>, also returning the draft's id (#268).</summary>
    public async Task<(int Id, string StoredFileName)> NewPendingDraftAsync(int uploaderUserId)
    {
        var stored = await NewDraftAsync(uploaderUserId);
        var id = 0;
        await WithDbAsync(async db => id = await db.CandidateDrafts.Where(d => d.StoredFileName == stored).Select(d => d.Id).SingleAsync());
        return (id, stored);
    }

    /// <summary>Runs something against the API's database in a context of its own, to arrange or check rows.</summary>
    public async Task WithDbAsync(Func<AppDbContext, Task> action)
    {
        using var scope = _factory.Services.CreateScope();
        await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    /// <summary>Puts a file in the API's Uploads folder and returns its path. Remove it with <see cref="DeleteStoredUpload"/>.</summary>
    public string WriteStoredUpload(string storedFileName, byte[] content)
    {
        var path = UploadPaths.Resolve(_factory.Services.GetRequiredService<IWebHostEnvironment>().ContentRootPath, storedFileName)!;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
        return path;
    }

    /// <summary>Inserts a role (job opening), open and active unless overridden, and returns its id.
    /// Pass recruiter user ids to assign them to it.</summary>
    public async Task<int> NewRoleAsync(DateTime? endDate = null, bool isActive = true, params int[] recruiterUserIds)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var role = new RoleAppliedOption
        {
            Name = $"Role-{Guid.NewGuid():N}", SortOrder = 1, IsActive = isActive,
            EndDate = endDate ?? DateTime.UtcNow.AddDays(30),
            Recruiters = recruiterUserIds.Distinct().Select(uid => new RoleRecruiter { UserId = uid }).ToList(),
        };
        db.RoleAppliedOptions.Add(role);
        await db.SaveChangesAsync();
        return role.Id;
    }

    /// <summary>
    /// Inserts a job opening whose evaluation rubric has the single criterion <paramref name="criterionKey"/>
    /// (committed) and returns the opening's id.
    /// </summary>
    public async Task<int> NewRoleWithRubricAsync(string criterionKey)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var rubric = new EvaluationRubric
        {
            Name = $"Rubric-{Guid.NewGuid():N}", IsDefault = false, IsActive = true,
            Bands = RubricBand.Defaults(),
        };
        rubric.Criteria.Add(new RubricCriterion
        {
            Domain = new RubricDomain { EvaluationRubric = rubric, Name = "Custom", Weight = 100, SortOrder = 1 },
            Key = criterionKey, Label = criterionKey, SortOrder = 1,
        });
        var role = new RoleAppliedOption
        {
            Name = $"Role-{Guid.NewGuid():N}", SortOrder = 1, IsActive = true,
            EndDate = DateTime.UtcNow.AddDays(30), EvaluationRubric = rubric,
        };
        db.RoleAppliedOptions.Add(role);
        await db.SaveChangesAsync();
        return role.Id;
    }

    /// <summary>Inserts a deactivated account (same password as the other seeded users) and returns its email.</summary>
    public async Task<string> NewInactiveUserAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = SeedUser(db, Roles.Recruiter);
        user.IsActive = false;
        await db.SaveChangesAsync();
        return user.Email;
    }

    /// <summary>
    /// A client for a second instance of the API on the same database, whose requests arrive from
    /// <paramref name="address"/>. The default client has no network address, so the per-address limits skip it (#267).
    /// Dispose the returned factory.
    /// </summary>
    public (HttpClient Client, IDisposable Host) ClientFrom(string address)
    {
        var host = _factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
            s.AddSingleton<Microsoft.AspNetCore.Hosting.IStartupFilter>(new FixedAddress(System.Net.IPAddress.Parse(address)))));
        return (host.CreateClient(), host);
    }

    private sealed class FixedAddress(System.Net.IPAddress address) : Microsoft.AspNetCore.Hosting.IStartupFilter
    {
        public Action<Microsoft.AspNetCore.Builder.IApplicationBuilder> Configure(Action<Microsoft.AspNetCore.Builder.IApplicationBuilder> next) => app =>
        {
            Microsoft.AspNetCore.Builder.UseExtensions.Use(app, (context, inner) =>
            {
                context.Connection.RemoteIpAddress = address;
                return inner(context);
            });
            next(app);
        };
    }

    /// <summary>A client that keeps no cookies, so a test decides which one each request sends (#284).</summary>
    public HttpClient ClientWithoutCookies() =>
        _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { HandleCookies = false });

    /// <summary>A client for a second instance of the API on the same database, and everything that instance logs (#280). Dispose the host.</summary>
    public (HttpClient Client, IReadOnlyCollection<string> Lines, IDisposable Host) ClientWithLog()
    {
        var log = new CapturedLog();
        var host = _factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
            s.AddSingleton<Microsoft.Extensions.Logging.ILoggerProvider>(log)));
        return (host.CreateClient(), log.Lines, host);
    }

    private sealed class CapturedLog : Microsoft.Extensions.Logging.ILoggerProvider, Microsoft.Extensions.Logging.ILogger
    {
        public System.Collections.Concurrent.ConcurrentQueue<string> Lines { get; } = new();
        public Microsoft.Extensions.Logging.ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;
        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId,
            TState state, Exception? exception, Func<TState, Exception?, string> formatter) => Lines.Enqueue($"{formatter(state, exception)} {exception}");
        public void Dispose() { }
    }

    /// <summary>Opens a web socket to the API, for the SignalR hub.</summary>
    public Task<System.Net.WebSockets.WebSocket> ConnectWebSocketAsync(string pathAndQuery) =>
        _factory.Server.CreateWebSocketClient().ConnectAsync(new Uri(_factory.Server.BaseAddress, pathAndQuery), CancellationToken.None);

    /// <summary>Logs in via the real endpoint and returns the access token.</summary>
    public async Task<string> LoginAsync(string email, string password = Password)
    {
        var resp = await Client.PostAsJsonAsync("/api/auth/login", new { email, password });
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("token").GetString()!;
    }

    /// <summary>Sends a request with an optional bearer token (null = anonymous).</summary>
    public Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string? token)
    {
        var req = new HttpRequestMessage(method, url);
        if (token is not null)
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return Client.SendAsync(req);
    }

    /// <summary>
    /// Sends a request with a JSON body. Needed for gates on POST actions: without a valid body the
    /// action answers 400 before authorization is the deciding factor, which proves nothing.
    /// </summary>
    public Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string? token, object body)
    {
        var req = new HttpRequestMessage(method, url) { Content = JsonContent.Create(body) };
        if (token is not null)
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return Client.SendAsync(req);
    }

    /// <summary>Sends a multipart form, as the upload and import endpoints expect, with an optional bearer token.</summary>
    public Task<HttpResponseMessage> SendMultipartAsync(string url, string? token, MultipartFormDataContent form)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = form };
        if (token is not null)
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return Client.SendAsync(req);
    }

    /// <summary>
    /// Deletes a file an upload test stored. The API under test writes into its real Uploads folder, so
    /// every test that stores a CV removes it again.
    /// </summary>
    public void DeleteStoredUpload(string storedFileName)
    {
        var env = _factory.Services.GetRequiredService<IWebHostEnvironment>();
        var path = UploadPaths.Resolve(env.ContentRootPath, storedFileName);
        if (path is not null && File.Exists(path)) File.Delete(path);
    }

    /// <summary>The names currently on disk in the test run's Uploads folder (#236): a before/after diff proves a
    /// rejected upload leaves nothing behind, without needing to know the random name it would have been given.</summary>
    public HashSet<string> UploadedFileNames()
    {
        var env = _factory.Services.GetRequiredService<IWebHostEnvironment>();
        var dir = Path.Combine(env.ContentRootPath, UploadPaths.FolderName);
        return Directory.Exists(dir) ? new HashSet<string>(Directory.GetFiles(dir).Select(Path.GetFileName)!) : [];
    }

    /// <summary>How many candidate drafts exist for a batch (#236): zero means a rejected upload wrote no row.</summary>
    public async Task<int> CandidateDraftCountAsync(string batchId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.CandidateDrafts.CountAsync(d => d.BatchId == batchId);
    }

    /// <summary>
    /// A one-page PDF carrying a single line of text that PdfPig can read. Unique text gives a unique
    /// hash, so the duplicate-CV check never trips across tests. Mirrors minimalPdf in client/e2e/seed.ts.
    /// </summary>
    public static byte[] MinimalPdf(string text)
    {
        var safe = text.Replace("\\", "").Replace("(", "").Replace(")", "");
        var content = $"BT /F1 12 Tf 56 760 Td ({safe}) Tj ET\n";
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 5 0 R >> >> /Contents 4 0 R >>",
            $"<< /Length {Encoding.Latin1.GetByteCount(content)} >>\nstream\n{content}endstream",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        ];
        var pdf = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(Encoding.Latin1.GetByteCount(pdf.ToString()));
            pdf.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }
        var xref = Encoding.Latin1.GetByteCount(pdf.ToString());
        pdf.Append($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var off in offsets) pdf.Append($"{off:D10} 00000 n \n");
        pdf.Append($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(pdf.ToString());
    }

    /// <summary>
    /// Inserts a candidate carrying a status history plus an interview on it, and returns the
    /// interview id. The history is the point: it is what the interview endpoint must not hand to
    /// an interviewer (issue #116).
    /// </summary>
    public async Task<int> NewInterviewWithHistoryAsync(bool assignInterviewer = true)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var candidate = new Candidate
        {
            FullName = $"Cand-{Guid.NewGuid():N}",
            Email = $"{Guid.NewGuid():N}@test.local",
            RelevantExperience = "3 Years",
            CurrentStatus = "Interview Scheduled",
        };
        candidate.StatusHistories.Add(new StatusHistory { Status = "Uploaded", ChangedBy = "test" });
        candidate.StatusHistories.Add(new StatusHistory
        {
            Status = "Interview Scheduled",
            ChangedBy = "test",
            Comment = "Focus on test design.",
        });
        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();

        var interview = new Interview { CandidateId = candidate.Id, ScheduledAt = DateTime.UtcNow.AddDays(1) };
        if (assignInterviewer) interview.Interviewers.Add(new InterviewInterviewer { UserId = InterviewerId });
        db.Interviews.Add(interview);
        await db.SaveChangesAsync();
        return interview.Id;
    }

    /// <summary>
    /// Returns the Summary of the most recent audit row for <paramref name="action"/>, polling up to ~5 s
    /// for the background worker to flush it. Returns null if no row arrives in time.
    /// </summary>
    public async Task<string?> LatestAuditSummaryAsync(string action)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var summary = await db.AuditLogs
                .Where(a => a.Action == action)
                .OrderByDescending(a => a.Id)
                .Select(a => a.Summary)
                .FirstOrDefaultAsync();
            if (summary is not null) return summary;
            await Task.Delay(100);
        }
        return null;
    }

    /// <summary>The newest audit row for an action on an entity, waiting up to ~5 s for the background queue. Null if none lands.</summary>
    public async Task<AuditLog?> AuditRowAsync(string action, int? entityId)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            AuditLog? row = null;
            await WithDbAsync(async db => row = await db.AuditLogs.AsNoTracking()
                .Where(a => a.Action == action && a.EntityId == entityId).OrderByDescending(a => a.Id).FirstOrDefaultAsync());
            if (row is not null) return row;
            await Task.Delay(100);
        }
        return null;
    }

    /// <summary>
    /// True when an audit row for <paramref name="action"/> on this entity has a summary containing <paramref name="text"/>.
    /// Audit rows are written through a background queue, so this waits a few seconds for one to land.
    /// </summary>
    public async Task<bool> AuditSummaryContainsAsync(string action, int entityId, string text)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var summaries = await db.AuditLogs
                .Where(a => a.Action == action && a.EntityId == entityId)
                .Select(a => a.Summary)
                .ToListAsync();
            if (summaries.Any(sm => sm != null && sm.Contains(text))) return true;
            await Task.Delay(100);
        }
        return false;
    }

    /// <summary>Inserts an interview on <paramref name="candidateId"/> with the given panel (committed) and returns its id.</summary>
    public async Task<int> NewInterviewAsync(int candidateId, params int[] interviewerUserIds)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var interview = new Interview
        {
            CandidateId = candidateId,
            ScheduledAt = DateTime.UtcNow.AddDays(1),
            Interviewers = interviewerUserIds.Distinct()
                .Select(uid => new InterviewInterviewer { UserId = uid }).ToList(),
        };
        db.Interviews.Add(interview);
        await db.SaveChangesAsync();
        return interview.Id;
    }

    /// <summary>Moves a candidate's creation and every status entry back to <paramref name="when"/> (committed), so a past interview time is not before they were added.</summary>
    public async Task AgeCandidateAsync(int candidateId, DateTime when)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var candidate = await db.Candidates.Include(c => c.StatusHistories).FirstAsync(c => c.Id == candidateId);
        candidate.CreatedAt = when;
        foreach (var h in candidate.StatusHistories) h.ChangedAt = when;
        await db.SaveChangesAsync();
    }

    /// <summary>Inserts one interviewer's evaluation (submitted or a draft) on an interview (committed).</summary>
    public async Task AddEvaluationAsync(int interviewId, int userId, bool submitted, int overallRating = 4)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.InterviewEvaluations.Add(new InterviewEvaluation
        {
            InterviewId = interviewId,
            InterviewerUserId = userId,
            OverallRating = overallRating,
            Recommendation = "Recommended",
            IsSubmitted = submitted,
            SubmittedAt = submitted ? DateTime.UtcNow : null,
        });
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Inserts a Draft offer that an Admin has rejected (committed): a Rejected approval is on record, which is
    /// what a rejection leaves behind on the way back to Draft. Returns its id.
    /// </summary>
    public async Task<int> NewRejectedDraftOfferAsync(int candidateId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var offer = new Offer
        {
            CandidateId = candidateId,
            JobTitle = "Engineer",
            BaseSalary = 90000,
            Currency = "USD",
            Status = "Draft",
            CreatedByUserId = AdminId,
            Approvals =
            [
                new OfferApproval { ApproverUserId = AdminId, Status = "Rejected", Comment = "too high", ReviewedAt = DateTime.UtcNow },
            ],
        };
        db.Offers.Add(offer);
        await db.SaveChangesAsync();
        return offer.Id;
    }

    /// <summary>How many timeline rows the candidate has for <paramref name="status"/> (committed data).</summary>
    public async Task<int> CountStatusRowsAsync(int candidateId, string status)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.StatusHistories.CountAsync(h => h.CandidateId == candidateId && h.Status == status);
    }

    public async Task<decimal> OfferSalaryAsync(int offerId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Offers.AsNoTracking().Where(o => o.Id == offerId).Select(o => o.BaseSalary).SingleAsync();
    }

    /// <summary>The offer's stored status, its candidate's stored status and how many audit rows name the offer.</summary>
    public async Task<(string OfferStatus, string CandidateStatus, int AuditRows)> OfferSnapshotAsync(int offerId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var offer = await db.Offers.AsNoTracking().Include(o => o.Candidate).SingleAsync(o => o.Id == offerId);
        var audit = await db.AuditLogs.CountAsync(a => a.EntityType == "Offer" && a.EntityId == offerId);
        return (offer.Status, offer.Candidate.CurrentStatus, audit);
    }

    /// <summary>
    /// Creates a new active user with the given role (committed) and returns their email and id.
    /// Useful in tests that need a real login and then need to deactivate or assert on that user.
    /// </summary>
    public async Task<(string Email, int Id)> NewActiveUserAsync(string role = Roles.Recruiter)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = new User
        {
            Name = $"{role}-{Guid.NewGuid():N}",
            Email = $"{role.ToLowerInvariant()}-{Guid.NewGuid():N}@test.local",
            PasswordHash = PasswordHasher.Hash(Password),
            MustChangePassword = false,
            IsActive = true,
            Roles = [new UserRole { Role = role }],
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return (user.Email, user.Id);
    }

    /// <summary>
    /// An active user who still has to change their temporary password (<c>MustChangePassword</c> true), as a user
    /// created by an admin or after an admin reset is. Signs in with <see cref="Password"/>.
    /// </summary>
    public async Task<(string Email, int Id)> NewMustChangePasswordUserAsync(string role = Roles.Recruiter)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = new User
        {
            Name = $"{role}-{Guid.NewGuid():N}",
            Email = $"{role.ToLowerInvariant()}-{Guid.NewGuid():N}@test.local",
            PasswordHash = PasswordHasher.Hash(Password),
            MustChangePassword = true,
            IsActive = true,
            Roles = [new UserRole { Role = role }],
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return (user.Email, user.Id);
    }

    /// <summary>Inserts an offer in the given status (committed) and returns its id.</summary>
    public async Task<int> NewOfferAsync(int candidateId, string status = "Draft")
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var offer = new Offer
        {
            CandidateId = candidateId,
            JobTitle = "Engineer",
            BaseSalary = 90000,
            Currency = "USD",
            Status = status,
            CreatedByUserId = AdminId,
        };
        db.Offers.Add(offer);
        await db.SaveChangesAsync();
        return offer.Id;
    }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFixture>
{
    public const string Name = "api";
}
