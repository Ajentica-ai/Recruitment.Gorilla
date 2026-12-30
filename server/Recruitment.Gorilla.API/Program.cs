using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Recruitment.Gorilla.API.Auth;
using Recruitment.Gorilla.API.Authorization;
using Recruitment.Gorilla.API.Data;
using Recruitment.Gorilla.API.Hubs;
using Recruitment.Gorilla.API.Models;
using Recruitment.Gorilla.API.Services;
using Recruitment.Gorilla.API.Services.Background;

var builder = WebApplication.CreateBuilder(args);

// Write log files under the project's Logs/ folder (referenced by log4net.config as %env{RG_LOG_DIR}).
Environment.SetEnvironmentVariable(
    "RG_LOG_DIR", Path.Combine(builder.Environment.ContentRootPath, "Logs"));

builder.Logging.ClearProviders();
builder.Logging.AddLog4Net("log4net.config");

// Every authenticated request must also be past any forced password change (#264). One policy, used in three places
// below because no single one is enough:
//  - a global MVC filter, which also covers [Authorize(Roles = ...)] endpoints (a Roles-only attribute builds its own
//    policy and does NOT combine with the default policy);
//  - DefaultPolicy, for a plain [Authorize] (the hub, which is not an MVC action);
//  - FallbackPolicy, for endpoints with no authorization metadata at all.
// The change-password endpoint stays reachable through the requirement's allow-list; [AllowAnonymous] endpoints
// (sign-in, refresh, sign-out) are skipped by all three.
var authenticatedAndPasswordChanged = new AuthorizationPolicyBuilder()
    .RequireAuthenticatedUser()
    .AddRequirements(new PasswordChangedRequirement())
    .Build();

builder.Services.AddControllers(options => options.Filters.Add(new AuthorizeFilter(authenticatedAndPasswordChanged)));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var connStr = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connStr))
    throw new InvalidOperationException(
        "ConnectionStrings:DefaultConnection is not configured. " +
        "Set it via user secrets (dotnet user-secrets set \"ConnectionStrings:DefaultConnection\" \"...\") " +
        "or environment variables.");

builder.Services.AddDbContext<AppDbContext>(opt =>
    opt.UseMySql(connStr, ServerVersion.AutoDetect(connStr),
        mySql => mySql.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery)));

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<CandidateService>();
builder.Services.AddScoped<CVParserService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<UserService>();
builder.Services.AddScoped<CurrentUser>();
builder.Services.AddScoped<StatusOptionService>();
builder.Services.AddScoped<ConfigurationService>();
builder.Services.AddScoped<DashboardService>();
builder.Services.AddScoped<InterviewService>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<OfferService>();
builder.Services.AddScoped<EvaluationShareService>();
builder.Services.AddScoped<EvaluationAccess>();
builder.Services.AddScoped<PanelAutoShareService>();
builder.Services.AddScoped<EvaluationRubricService>();
builder.Services.AddScoped<AnalyticsService>();
builder.Services.AddScoped<CandidateDraftService>();
builder.Services.AddScoped<CvFileIntake>();
builder.Services.AddScoped<CvTextBackfillService>();
builder.Services.AddHostedService<CvTextBackfillWorker>();
builder.Services.AddScoped<CandidateImportService>();
builder.Services.AddScoped<AuditService>();
builder.Services.AddSingleton<UserGuideService>();
builder.Services.AddSingleton<IAuditLogQueue, AuditLogQueue>();
builder.Services.AddHostedService<AuditLogBatchWorker>();
builder.Services.AddScoped<ICVUploadProgressNotifier, CVUploadProgressNotifier>();
builder.Services.AddSignalR();
builder.Services.AddSingleton<Microsoft.AspNetCore.SignalR.IUserIdProvider, SubjectUserIdProvider>();
builder.Services.Configure<SmtpOptions>(builder.Configuration.GetSection("Smtp"));
builder.Services.AddScoped<ISmtpTransport, MailKitSmtpTransport>();
builder.Services.Configure<EmailApiOptions>(builder.Configuration.GetSection("EmailApi"));
builder.Services.Configure<EmailProviderOptions>(builder.Configuration.GetSection("Email"));
builder.Services.AddHttpClient<IEmailApiTransport, HttpEmailApiTransport>((sp, http) =>
{
    // The base URL itself is admin-editable at any time, so it's resolved per request rather than
    // baked into this HttpClient; only the timeout is fixed at startup (config-only, not stored on
    // the settings row — see EmailApiOptions).
    var options = sp.GetRequiredService<IOptions<EmailApiOptions>>().Value;
    http.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
})
    // No automatic redirects: .NET forwards custom headers (including X-API-Key) and, for 307/308,
    // the request body across a redirect. A compromised or misconfigured notification service could
    // otherwise redirect the key and the email content to a host nobody approved.
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
builder.Services.AddSingleton<SecretProtector>();
builder.Services.AddScoped<IEmailSettingsResolver, EmailSettingsResolver>();
builder.Services.AddScoped<EmailSettingsService>();
builder.Services.AddScoped<IEmailDispatcher, EmailDispatcher>();
builder.Services.AddScoped<EmailService>();
builder.Services.AddScoped<EmailOutboxService>();
builder.Services.AddScoped<CandidateEmailService>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<EmailOutboxProcessor>();
builder.Services.AddSingleton<IEmailOutboxSignal, EmailOutboxSignal>();
builder.Services.AddHostedService<EmailOutboxWorker>();
builder.Services.Configure<SlackOptions>(builder.Configuration.GetSection("Slack"));
builder.Services.AddHttpClient<ISlackTransport, HttpSlackTransport>((sp, http) =>
{
    var options = sp.GetRequiredService<IOptions<SlackOptions>>().Value;
    http.BaseAddress = new Uri(options.ApiBaseUrl);
    http.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
});
builder.Services.AddScoped<ISlackSettingsResolver, SlackSettingsResolver>();
builder.Services.AddScoped<SlackSettingsService>();
builder.Services.AddScoped<SlackService>();
builder.Services.AddSingleton<ISlackQueue, SlackQueue>();
builder.Services.AddMemoryCache();
builder.Services.AddAuthRateLimits();
builder.Services.Configure<HrDirectoryOptions>(builder.Configuration.GetSection("HrDirectory"));
builder.Services.AddHttpClient<IHrDirectoryTransport, HttpHrDirectoryTransport>((sp, http) =>
{
    http.Timeout = TimeSpan.FromSeconds(sp.GetRequiredService<IOptions<HrDirectoryOptions>>().Value.TimeoutSeconds);
    http.MaxResponseContentBufferSize = 1024 * 1024;
})
    // No redirects, as for the email API: one would forward the key to a host nobody approved.
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
builder.Services.AddScoped<IHrDirectorySettingsResolver, HrDirectorySettingsResolver>();
builder.Services.AddScoped<HrDirectorySettingsService>();
builder.Services.AddScoped<EmployeeDirectoryService>();
builder.Services.AddHostedService<SlackQueueWorker>();
builder.Services.Configure<EvaluationReminderOptions>(builder.Configuration.GetSection(EvaluationReminderOptions.Section));
builder.Services.AddScoped<EvaluationReminderService>();
builder.Services.AddHostedService<EvaluationReminderWorker>();
builder.Services.AddScoped<RefreshTokenPurge>();
builder.Services.AddScoped<LogFilePurge>();
builder.Services.AddHostedService<HousekeepingWorker>();
builder.Services.AddSingleton<IAuthorizationHandler, PasswordChangedHandler>();

var jwtKey = builder.Configuration["Jwt:Key"]
    ?? throw new InvalidOperationException("Jwt:Key is not configured. Set it via user secrets.");
if (Encoding.UTF8.GetByteCount(jwtKey) < 32)
    throw new InvalidOperationException("Jwt:Key must be at least 32 bytes (256 bits) for HS256.");

// Root key for encrypting secrets stored at rest (the in-app SMTP password). Must be stable across
// restarts/containers, else stored ciphertext becomes undecryptable.
var encryptionKey = builder.Configuration["Encryption:Key"]
    ?? throw new InvalidOperationException(
        "Encryption:Key is not configured. Set it via user secrets " +
        "(dotnet user-secrets set \"Encryption:Key\" \"<32+ char random string>\") or environment variables.");
if (Encoding.UTF8.GetByteCount(encryptionKey) < 16)
    throw new InvalidOperationException("Encryption:Key must be at least 16 characters.");

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            RequireExpirationTime = true,
            RequireSignedTokens = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidAudience = builder.Configuration["Jwt:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256], // pin algorithm (prevents alg-confusion)
            ClockSkew = TimeSpan.Zero,
            NameClaimType = JwtRegisteredClaimNames.Sub,
            RoleClaimType = ClaimTypes.Role,
        };
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                var path = context.HttpContext.Request.Path;
                if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs"))
                {
                    context.Token = accessToken;
                }
                return Task.CompletedTask;
            },
            OnTokenValidated = async context =>
            {
                var sub = context.Principal?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
                if (!int.TryParse(sub, out var userId))
                {
                    context.Fail("Invalid subject claim.");
                    return;
                }
                var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
                var user = await db.Users
                    .Where(u => u.Id == userId)
                    .Select(u => new { u.IsActive, u.PasswordChangedAt })
                    .FirstOrDefaultAsync();
                if (user?.IsActive != true)
                {
                    context.Fail("User is inactive.");
                    return;
                }
                // Reject access tokens issued before the most recent password change.
                if (user.PasswordChangedAt is { } changedAt)
                {
                    var iatClaim = context.Principal?.FindFirst(JwtRegisteredClaimNames.Iat)?.Value;
                    if (long.TryParse(iatClaim, out var iatUnix))
                    {
                        var issuedAt = DateTimeOffset.FromUnixTimeSeconds(iatUnix).UtcDateTime;
                        if (issuedAt < changedAt)
                            context.Fail("Token predates the last password change.");
                    }
                }
            }
        };
    });

// Default-deny: every endpoint requires an authenticated user (unless [AllowAnonymous]),
// and a user with a pending forced password change is blocked from all but the
// change-password endpoint (see authenticatedAndPasswordChanged above, #264).
builder.Services.AddAuthorization(options =>
{
    options.DefaultPolicy = authenticatedAndPasswordChanged;
    options.FallbackPolicy = authenticatedAndPasswordChanged;
});

var allowedOrigins = builder.Configuration.GetSection("AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(opt =>
    opt.AddDefaultPolicy(p => p.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod()));

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseForwardedHeaders(AuthRateLimits.ForwardedAddress());
app.UseCors();
// Before authentication and the password check, so a flood of sign-ins costs nothing but the refusal (#267).
app.UseRateLimiter();
app.UseAuthentication();
// After authentication: the browser's Origin feeds the absolute links in emails and Slack (#327), and is
// only remembered for background work when the caller is signed in.
app.Use(PublicLinks.TrackRequestOriginAsync);
app.UseAuthorization();
app.MapControllers();

// The CV upload progress hub. Everything around it already assumed this line
// existed — the client connects to /hubs/cv-upload, the JWT handler above
// reads the token off the query string specifically for paths under /hubs, and
// CVUploadProgressNotifier is registered and injected with IHubContext — but
// the endpoint was never mapped, so every negotiate returned 404 and the
// live parsing progress never arrived.
app.MapHub<CVUploadHub>("/hubs/cv-upload");

// Apply pending migrations and seed the first Super Admin from config (once, when the
// Users table is empty). The seed reuses the existing Auth:PasswordHash so the current
// admin keeps its password, now logging in by email.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.Migrate();

    await SuperAdminSeeder.SeedAsync(db, app.Configuration, app.Logger);
}

app.Logger.LogInformation("Recruitment.Gorilla API starting in {Environment} environment.",
    app.Environment.EnvironmentName);

app.Run();

// Exposes the implicit top-level Program class to the test project (WebApplicationFactory<Program>).
public partial class Program;
