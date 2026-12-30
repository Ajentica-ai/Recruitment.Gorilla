using Microsoft.EntityFrameworkCore;
using Recruitment.Gorilla.API.Models;
using Recruitment.Gorilla.API.Services;

namespace Recruitment.Gorilla.API.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Candidate> Candidates => Set<Candidate>();
    public DbSet<CVFile> CVFiles => Set<CVFile>();
    public DbSet<StatusHistory> StatusHistories => Set<StatusHistory>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<StatusOption> StatusOptions => Set<StatusOption>();
    public DbSet<StatusTransition> StatusTransitions => Set<StatusTransition>();
    public DbSet<RoleAppliedOption> RoleAppliedOptions => Set<RoleAppliedOption>();
    public DbSet<RoleRecruiter> RoleRecruiters => Set<RoleRecruiter>();
    public DbSet<SkillOption> SkillOptions => Set<SkillOption>();
    public DbSet<CandidateSourceOption> CandidateSourceOptions => Set<CandidateSourceOption>();
    public DbSet<CandidateSkill> CandidateSkills => Set<CandidateSkill>();
    public DbSet<User> Users => Set<User>();
    public DbSet<UserRole> UserRoles => Set<UserRole>();
    public DbSet<Interview> Interviews => Set<Interview>();
    public DbSet<InterviewInterviewer> InterviewInterviewers => Set<InterviewInterviewer>();
    public DbSet<EvaluationReminder> EvaluationReminders => Set<EvaluationReminder>();
    public DbSet<InterviewEvaluation> InterviewEvaluations => Set<InterviewEvaluation>();
    public DbSet<InterviewEvaluationItem> InterviewEvaluationItems => Set<InterviewEvaluationItem>();
    public DbSet<InterviewTypeOption> InterviewTypeOptions => Set<InterviewTypeOption>();
    public DbSet<JobOpeningOption> JobOpeningOptions => Set<JobOpeningOption>();
    public DbSet<InterviewTag> InterviewTags => Set<InterviewTag>();
    public DbSet<InterviewEvent> InterviewEvents => Set<InterviewEvent>();
    public DbSet<EvaluationAccessGrant> EvaluationAccessGrants => Set<EvaluationAccessGrant>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<EmailSetting> EmailSettings => Set<EmailSetting>();
    public DbSet<OutboundEmail> OutboundEmails => Set<OutboundEmail>();
    public DbSet<CandidateEmailTemplate> CandidateEmailTemplates => Set<CandidateEmailTemplate>();
    public DbSet<CandidateEmail> CandidateEmails => Set<CandidateEmail>();
    public DbSet<SlackSetting> SlackSettings => Set<SlackSetting>();
    public DbSet<HrDirectorySetting> HrDirectorySettings => Set<HrDirectorySetting>();
    public DbSet<NotificationChannelSetting> NotificationChannelSettings => Set<NotificationChannelSetting>();
    public DbSet<Offer> Offers => Set<Offer>();
    public DbSet<OfferApproval> OfferApprovals => Set<OfferApproval>();
    public DbSet<EvaluationRubric> EvaluationRubrics => Set<EvaluationRubric>();
    public DbSet<RubricCriterion> RubricCriteria => Set<RubricCriterion>();
    public DbSet<CandidateDraft> CandidateDrafts => Set<CandidateDraft>();
    public DbSet<CandidateEducation> CandidateEducations => Set<CandidateEducation>();
    public DbSet<CandidateExperience> CandidateExperiences => Set<CandidateExperience>();

    /// <summary>
    /// Marks every DateTime coming out of MySQL as UTC — see <see cref="UtcDateTimeConverter"/>.
    /// Note this makes EF unable to translate member access (e.g. <c>.Date</c>) on a DateTime column
    /// into SQL; group or project such values in memory instead.
    /// </summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        builder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        builder.Properties<DateTime?>().HaveConversion<NullableUtcDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Candidate>(e =>
        {
            e.HasKey(c => c.Id);
            e.Property(c => c.FullName).HasMaxLength(200).IsRequired();
            e.Property(c => c.Email).HasMaxLength(200).IsRequired();
            e.Property(c => c.Phone).HasMaxLength(50);
            e.Property(c => c.CurrentTitle).HasMaxLength(200);
            e.Property(c => c.RelevantExperience).HasMaxLength(100).IsRequired();
            e.Property(c => c.LinkedInUrl).HasMaxLength(500);
            e.Property(c => c.GithubUrl).HasMaxLength(500);
            e.Property(c => c.PortfolioUrl).HasMaxLength(500);
            e.Property(c => c.Location).HasMaxLength(200);
            e.Property(c => c.LeetCodeUrl).HasMaxLength(500);
            e.Property(c => c.CodeforcesUrl).HasMaxLength(500);
            e.Property(c => c.HackerRankUrl).HasMaxLength(500);
            e.Property(c => c.GitLabUrl).HasMaxLength(500);
            e.Property(c => c.AppliedRole).HasMaxLength(150);
            e.Property(c => c.ReferenceName).HasMaxLength(200);
            e.Property(c => c.ReferenceEmail).HasMaxLength(200);
            e.Property(c => c.ReferenceEmployeeId).HasMaxLength(100);
            e.Property(c => c.ReferenceSource).HasMaxLength(20);
            e.HasIndex(c => c.ReferenceEmployeeId);
            e.Property(c => c.CurrentStatus).HasMaxLength(100).IsRequired();
            e.Property(c => c.BatchId).HasMaxLength(100);
            e.Property(c => c.BatchName).HasMaxLength(255);
            e.Property(c => c.SourceDetail).HasMaxLength(300);
            // Named explicitly: once a string is indexed, EF would otherwise shrink it to varchar(255).
            e.Property(c => c.Skills).HasColumnType("longtext");
            e.Property(c => c.Summary).HasColumnType("longtext");
            e.HasIndex(c => new { c.Skills, c.Summary }).IsFullText();
            e.HasOne(c => c.RoleAppliedOption)
             .WithMany()
             .HasForeignKey(c => c.RoleAppliedOptionId)
             .OnDelete(DeleteBehavior.Restrict);
            // Restrict, like the role FK: a source in use is soft-disabled rather than deleted.
            e.HasOne(c => c.SourceOption)
             .WithMany(s => s.Candidates)
             .HasForeignKey(c => c.SourceOptionId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(c => c.OwnerUser)
             .WithMany()
             .HasForeignKey(c => c.OwnerUserId)
             .OnDelete(DeleteBehavior.SetNull);
            e.HasMany(c => c.Educations)
             .WithOne(ed => ed.Candidate)
             .HasForeignKey(ed => ed.CandidateId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasMany(c => c.Experiences)
             .WithOne(ex => ex.Candidate)
             .HasForeignKey(ex => ex.CandidateId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CVFile>(e =>
        {
            e.HasKey(f => f.Id);
            e.Property(f => f.OriginalFileName).HasMaxLength(500).IsRequired();
            e.Property(f => f.StoredFileName).HasMaxLength(500).IsRequired();
            e.Property(f => f.FileType).HasMaxLength(10).IsRequired();
            e.Property(f => f.FileHash).HasMaxLength(64);
            e.HasIndex(f => f.FileHash);
            e.Property(f => f.RawText).HasColumnType("longtext");
            e.HasIndex(f => f.RawText).IsFullText();
            e.HasOne(f => f.Candidate)
             .WithMany(c => c.CVFiles)
             .HasForeignKey(f => f.CandidateId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<StatusHistory>(e =>
        {
            e.HasKey(s => s.Id);
            e.Property(s => s.Status).HasMaxLength(100).IsRequired();
            e.Property(s => s.ChangedBy).HasMaxLength(200).IsRequired();
            e.Property(s => s.TaskDetails).HasMaxLength(1000);
            e.Property(s => s.SubmissionUrl).HasMaxLength(1000);
            e.HasOne(s => s.Candidate)
             .WithMany(c => c.StatusHistories)
             .HasForeignKey(s => s.CandidateId)
             .OnDelete(DeleteBehavior.Cascade);
            // "Interview Completed" entries link to the interview they summarize. Independent
            // of Interview.StatusHistoryId (scheduled entry); both cross-links are SetNull.
            e.HasOne(s => s.Interview)
             .WithMany()
             .HasForeignKey(s => s.InterviewId)
             .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<AuditLog>(e =>
        {
            e.HasKey(a => a.Id);
            e.Property(a => a.ActorName).HasMaxLength(200).IsRequired();
            e.Property(a => a.Action).HasMaxLength(80).IsRequired();
            e.Property(a => a.EntityType).HasMaxLength(50);
            e.Property(a => a.Summary).HasMaxLength(400);
            e.Property(a => a.Details).HasMaxLength(1000);
            e.HasIndex(a => a.Timestamp);
            e.HasIndex(a => a.ActorUserId);
            e.HasIndex(a => new { a.EntityType, a.EntityId });
        });

        modelBuilder.Entity<EmailSetting>(e =>
        {
            e.HasKey(s => s.Id);
            e.Property(s => s.Provider).HasMaxLength(16).IsRequired().HasDefaultValue(EmailProviders.Smtp);
            e.Property(s => s.Host).HasMaxLength(200).IsRequired();
            e.Property(s => s.User).HasMaxLength(200);
            e.Property(s => s.PasswordEncrypted).HasMaxLength(1000);
            e.Property(s => s.FromAddress).HasMaxLength(200).IsRequired();
            e.Property(s => s.FromName).HasMaxLength(200).IsRequired();
            e.Property(s => s.ApiBaseUrl).HasMaxLength(500);
            e.Property(s => s.ApiKeyEncrypted).HasMaxLength(1000);
            e.Property(s => s.AllowedRecipientDomains).HasMaxLength(500);
        });

        modelBuilder.Entity<SlackSetting>(e =>
        {
            e.HasKey(s => s.Id);
            e.Property(s => s.BotTokenEncrypted).HasMaxLength(1000);
        });

        modelBuilder.Entity<HrDirectorySetting>(e =>
        {
            e.HasKey(s => s.Id);
            e.Property(s => s.BaseUrl).HasMaxLength(500);
            e.Property(s => s.ApiKeyEncrypted).HasMaxLength(1000);
        });

        modelBuilder.Entity<OutboundEmail>(e =>
        {
            e.HasKey(o => o.Id);
            e.Property(o => o.Reference).HasMaxLength(36).IsRequired();
            e.Property(o => o.ToEmail).HasMaxLength(320).IsRequired();
            e.Property(o => o.ToName).HasMaxLength(200).IsRequired();
            e.Property(o => o.Subject).HasMaxLength(400).IsRequired();
            e.Property(o => o.HtmlBody).HasColumnType("longtext").IsRequired();
            e.Property(o => o.CalendarFileName).HasMaxLength(255);
            e.Property(o => o.CalendarMethod).HasMaxLength(20);
            e.Property(o => o.Status).HasMaxLength(16).IsRequired();
            e.Property(o => o.Provider).HasMaxLength(16);
            e.Property(o => o.LastError).HasMaxLength(1000);
            e.Property(o => o.ProviderMessageId).HasMaxLength(200);
            e.HasIndex(o => o.Reference).IsUnique();
            // The processor's due-work query filters on exactly these two columns.
            e.HasIndex(o => new { o.Status, o.NextAttemptAt });
        });

        modelBuilder.Entity<CandidateEmailTemplate>(e =>
        {
            e.HasKey(t => t.Key);
            e.Property(t => t.Key).HasMaxLength(40);
            e.Property(t => t.Subject).HasMaxLength(200).IsRequired();
            e.Property(t => t.Body).HasColumnType("longtext").IsRequired();
            // Every template starts off: nothing is sent to a candidate until an admin decides so (#15).
            e.HasData(
                new CandidateEmailTemplate { Key = "ApplicationReceived", Subject = "We received your application", Body = "Hi {{candidate_name}},\n\nThank you for applying for {{role_title}}. We have received your application and will review it.\n\nWe will contact you about the next step.\n\nKind regards,\nThe recruitment team", UpdatedAt = new DateTime(2026, 12, 30, 0, 0, 0, DateTimeKind.Utc) },
                new CandidateEmailTemplate { Key = "TechnicalAssessment", Subject = "Your technical assessment", Body = "Hi {{candidate_name}},\n\nThe next step for {{role_title}} is a technical assessment. Here are the details:\n\n{{task_details}}\n\nReply to this email if anything is unclear.\n\nKind regards,\n{{recruiter_name}}", UpdatedAt = new DateTime(2026, 12, 30, 0, 0, 0, DateTimeKind.Utc) },
                new CandidateEmailTemplate { Key = "InterviewInvitation", Subject = "Interview invitation: {{role_title}}", Body = "Hi {{candidate_name}},\n\nWe would like to invite you to an interview for {{role_title}}.\n\nWhen: {{interview_datetime}}\nLength: {{interview_duration}}\n\nThe attached calendar invite shows the time in your own time zone. If you cannot make it, reply to this email.\n\nKind regards,\n{{recruiter_name}}", UpdatedAt = new DateTime(2026, 12, 30, 0, 0, 0, DateTimeKind.Utc) },
                new CandidateEmailTemplate { Key = "InterviewCancelled", Subject = "Your interview has been cancelled", Body = "Hi {{candidate_name}},\n\nYour interview for {{role_title}} on {{interview_datetime}} has been cancelled. Please remove it from your calendar.\n\nWe will contact you if there is a new time.\n\nKind regards,\n{{recruiter_name}}", UpdatedAt = new DateTime(2026, 12, 30, 0, 0, 0, DateTimeKind.Utc) },
                new CandidateEmailTemplate { Key = "StatusUpdate", Subject = "An update on your application", Body = "Hi {{candidate_name}},\n\nYour application for {{role_title}} has moved to: {{status}}.\n\nWe will contact you about the next step.\n\nKind regards,\n{{recruiter_name}}", UpdatedAt = new DateTime(2026, 12, 30, 0, 0, 0, DateTimeKind.Utc) },
                new CandidateEmailTemplate { Key = "Rejection", Subject = "Your application for {{role_title}}", Body = "Hi {{candidate_name}},\n\nThank you for your interest in {{role_title}} and for the time you gave us. We have decided not to move forward with your application.\n\nWe wish you all the best.\n\nKind regards,\nThe recruitment team", UpdatedAt = new DateTime(2026, 12, 30, 0, 0, 0, DateTimeKind.Utc) }
            );
        });

        modelBuilder.Entity<CandidateEmail>(e =>
        {
            e.HasKey(m => m.Id);
            e.Property(m => m.TemplateKey).HasMaxLength(40);
            e.Property(m => m.ToEmail).HasMaxLength(320).IsRequired();
            e.Property(m => m.Subject).HasMaxLength(200).IsRequired();
            e.Property(m => m.Body).HasColumnType("longtext").IsRequired();
            e.Property(m => m.Status).HasMaxLength(16).IsRequired();
            e.Property(m => m.SentByName).HasMaxLength(200).IsRequired();
            e.HasOne(m => m.Candidate).WithMany().HasForeignKey(m => m.CandidateId).OnDelete(DeleteBehavior.Cascade);
            // The outbox row is purged after its retention period; this record stays.
            e.HasOne(m => m.OutboundEmail).WithMany().HasForeignKey(m => m.OutboundEmailId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(m => m.InterviewId);
        });

        modelBuilder.Entity<NotificationChannelSetting>(e =>
        {
            e.HasKey(s => s.Category);
            e.Property(s => s.Category).HasMaxLength(64);
        });

        modelBuilder.Entity<RefreshToken>(e =>
        {
            e.HasKey(t => t.Id);
            e.Property(t => t.TokenHash).HasMaxLength(100).IsRequired();
            e.Property(t => t.Username).HasMaxLength(200).IsRequired();
            e.Property(t => t.ReplacedByTokenHash).HasMaxLength(100);
            e.Ignore(t => t.IsActive);
            e.HasIndex(t => t.TokenHash).IsUnique();
        });

        modelBuilder.Entity<StatusOption>(e =>
        {
            e.HasKey(s => s.Id);
            e.Property(s => s.Name).HasMaxLength(100).IsRequired();
            e.Property(s => s.IsInitial).HasDefaultValue(false);
            e.Property(s => s.IsActive).HasDefaultValue(true);
            e.HasIndex(s => s.Name).IsUnique();

            e.HasData(
                new StatusOption { Id = 1, Name = "Reject", SortOrder = 14, IsInitial = true, IsActive = true, CreatedAt = new DateTime(2026, 06, 29, 0, 0, 0, DateTimeKind.Utc) },
                new StatusOption { Id = 2, Name = "Call for Interview", SortOrder = 8, IsInitial = false, IsActive = true, CreatedAt = new DateTime(2026, 06, 29, 0, 0, 0, DateTimeKind.Utc) },
                new StatusOption { Id = 3, Name = "Interview Scheduled", SortOrder = 9, IsInitial = false, IsActive = true, CreatedAt = new DateTime(2026, 06, 29, 0, 0, 0, DateTimeKind.Utc) },
                new StatusOption { Id = 4, Name = "Not Available", SortOrder = 12, IsInitial = true, IsActive = true, CreatedAt = new DateTime(2026, 06, 29, 0, 0, 0, DateTimeKind.Utc) },
                new StatusOption { Id = 5, Name = "Technical Assessment", SortOrder = 3, IsInitial = false, IsActive = true, CreatedAt = new DateTime(2026, 06, 29, 0, 0, 0, DateTimeKind.Utc) },
                new StatusOption { Id = 6, Name = "Submission Received", SortOrder = 4, IsInitial = false, IsActive = true, CreatedAt = new DateTime(2026, 06, 29, 0, 0, 0, DateTimeKind.Utc) },
                new StatusOption { Id = 7, Name = "Code Review", SortOrder = 5, IsInitial = false, IsActive = true, CreatedAt = new DateTime(2026, 06, 29, 0, 0, 0, DateTimeKind.Utc) },
                new StatusOption { Id = 8, Name = "Interview Completed", SortOrder = 10, IsInitial = false, IsActive = true, CreatedAt = new DateTime(2026, 06, 29, 0, 0, 0, DateTimeKind.Utc) },
                new StatusOption { Id = 9, Name = "Recommended", SortOrder = 11, IsInitial = false, IsActive = true, CreatedAt = new DateTime(2026, 06, 29, 0, 0, 0, DateTimeKind.Utc) },
                new StatusOption { Id = 10, Name = "No Submission", SortOrder = 6, IsInitial = false, IsActive = true, CreatedAt = new DateTime(2026, 06, 29, 0, 0, 0, DateTimeKind.Utc) },
                new StatusOption { Id = 11, Name = "Not Recommended", SortOrder = 13, IsInitial = false, IsActive = true, CreatedAt = new DateTime(2026, 06, 29, 0, 0, 0, DateTimeKind.Utc) },
                new StatusOption { Id = 12, Name = "Discontinued", SortOrder = 15, IsInitial = true, IsActive = true, CreatedAt = new DateTime(2026, 06, 29, 0, 0, 0, DateTimeKind.Utc) },
                new StatusOption { Id = 13, Name = "Uploaded", SortOrder = 1, IsInitial = true, IsActive = true, CreatedAt = new DateTime(2026, 06, 29, 0, 0, 0, DateTimeKind.Utc) },
                new StatusOption { Id = 14, Name = "Ask for Assessment", SortOrder = 2, IsInitial = false, IsActive = true, CreatedAt = new DateTime(2026, 06, 29, 0, 0, 0, DateTimeKind.Utc) },
                new StatusOption { Id = 15, Name = "Offer Preparation", SortOrder = 12, IsInitial = false, IsActive = true, CreatedAt = new DateTime(2026, 06, 29, 0, 0, 0, DateTimeKind.Utc) },
                new StatusOption { Id = 16, Name = "Offer Extended", SortOrder = 13, IsInitial = false, IsActive = true, CreatedAt = new DateTime(2026, 06, 29, 0, 0, 0, DateTimeKind.Utc) },
                new StatusOption { Id = 17, Name = "Offer Accepted", SortOrder = 14, IsInitial = false, IsActive = true, CreatedAt = new DateTime(2026, 06, 29, 0, 0, 0, DateTimeKind.Utc) },
                new StatusOption { Id = 18, Name = "Offer Declined", SortOrder = 15, IsInitial = false, IsActive = true, CreatedAt = new DateTime(2026, 06, 29, 0, 0, 0, DateTimeKind.Utc) },
                new StatusOption { Id = 19, Name = "Hired", SortOrder = 16, IsInitial = false, IsActive = true, CreatedAt = new DateTime(2026, 06, 29, 0, 0, 0, DateTimeKind.Utc) }
            );
        });

        modelBuilder.Entity<StatusTransition>(e =>
        {
            e.HasKey(t => t.Id);
            e.Property(t => t.IsActive).HasDefaultValue(true);
            e.HasOne(t => t.FromStatusOption)
             .WithMany()
             .HasForeignKey(t => t.FromStatusOptionId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(t => t.ToStatusOption)
             .WithMany()
             .HasForeignKey(t => t.ToStatusOptionId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(t => new { t.FromStatusOptionId, t.ToStatusOptionId }).IsUnique();

            e.HasData(
                new StatusTransition { Id = 1, FromStatusOptionId = 13, ToStatusOptionId = 14, SortOrder = 1, IsActive = true },
                new StatusTransition { Id = 2, FromStatusOptionId = 13, ToStatusOptionId = 4, SortOrder = 2, IsActive = true },
                new StatusTransition { Id = 3, FromStatusOptionId = 13, ToStatusOptionId = 1, SortOrder = 3, IsActive = true },
                new StatusTransition { Id = 4, FromStatusOptionId = 13, ToStatusOptionId = 12, SortOrder = 4, IsActive = true },
                new StatusTransition { Id = 5, FromStatusOptionId = 14, ToStatusOptionId = 5, SortOrder = 1, IsActive = true },
                new StatusTransition { Id = 6, FromStatusOptionId = 14, ToStatusOptionId = 4, SortOrder = 2, IsActive = true },
                new StatusTransition { Id = 7, FromStatusOptionId = 14, ToStatusOptionId = 12, SortOrder = 3, IsActive = true },
                new StatusTransition { Id = 8, FromStatusOptionId = 5, ToStatusOptionId = 6, SortOrder = 1, IsActive = true },
                new StatusTransition { Id = 9, FromStatusOptionId = 5, ToStatusOptionId = 10, SortOrder = 2, IsActive = true },
                new StatusTransition { Id = 10, FromStatusOptionId = 5, ToStatusOptionId = 4, SortOrder = 3, IsActive = true },
                new StatusTransition { Id = 11, FromStatusOptionId = 5, ToStatusOptionId = 12, SortOrder = 4, IsActive = true },
                new StatusTransition { Id = 12, FromStatusOptionId = 6, ToStatusOptionId = 7, SortOrder = 1, IsActive = true },
                new StatusTransition { Id = 13, FromStatusOptionId = 7, ToStatusOptionId = 2, SortOrder = 1, IsActive = true },
                new StatusTransition { Id = 14, FromStatusOptionId = 7, ToStatusOptionId = 11, SortOrder = 2, IsActive = true },
                new StatusTransition { Id = 15, FromStatusOptionId = 7, ToStatusOptionId = 4, SortOrder = 3, IsActive = true },
                new StatusTransition { Id = 16, FromStatusOptionId = 7, ToStatusOptionId = 12, SortOrder = 4, IsActive = true },
                new StatusTransition { Id = 17, FromStatusOptionId = 2, ToStatusOptionId = 3, SortOrder = 1, IsActive = true },
                new StatusTransition { Id = 18, FromStatusOptionId = 2, ToStatusOptionId = 4, SortOrder = 2, IsActive = true },
                new StatusTransition { Id = 19, FromStatusOptionId = 2, ToStatusOptionId = 12, SortOrder = 3, IsActive = true },
                new StatusTransition { Id = 20, FromStatusOptionId = 3, ToStatusOptionId = 8, SortOrder = 1, IsActive = true },
                new StatusTransition { Id = 21, FromStatusOptionId = 3, ToStatusOptionId = 4, SortOrder = 2, IsActive = true },
                new StatusTransition { Id = 22, FromStatusOptionId = 3, ToStatusOptionId = 12, SortOrder = 3, IsActive = true },
                new StatusTransition { Id = 23, FromStatusOptionId = 8, ToStatusOptionId = 9, SortOrder = 1, IsActive = true },
                new StatusTransition { Id = 24, FromStatusOptionId = 8, ToStatusOptionId = 11, SortOrder = 2, IsActive = true },
                new StatusTransition { Id = 25, FromStatusOptionId = 8, ToStatusOptionId = 4, SortOrder = 3, IsActive = true },
                new StatusTransition { Id = 26, FromStatusOptionId = 8, ToStatusOptionId = 12, SortOrder = 4, IsActive = true },
                new StatusTransition { Id = 27, FromStatusOptionId = 9, ToStatusOptionId = 12, SortOrder = 1, IsActive = true },
                new StatusTransition { Id = 28, FromStatusOptionId = 11, ToStatusOptionId = 12, SortOrder = 1, IsActive = true },
                new StatusTransition { Id = 29, FromStatusOptionId = 4, ToStatusOptionId = 12, SortOrder = 1, IsActive = true },
                // Uploaded -> Call for Interview
                new StatusTransition { Id = 30, FromStatusOptionId = 13, ToStatusOptionId = 2, SortOrder = 5, IsActive = true },
                // Interview Completed -> Interview Scheduled (re-schedule another round)
                new StatusTransition { Id = 31, FromStatusOptionId = 8, ToStatusOptionId = 3, SortOrder = 5, IsActive = true },
                // Interview Scheduled -> Call for Interview (a cancelled booking returns here to be re-booked)
                new StatusTransition { Id = 50, FromStatusOptionId = 3, ToStatusOptionId = 2, SortOrder = 4, IsActive = true },
                // Recommended -> Offer stages
                new StatusTransition { Id = 32, FromStatusOptionId = 9, ToStatusOptionId = 15, SortOrder = 2, IsActive = true },
                new StatusTransition { Id = 33, FromStatusOptionId = 9, ToStatusOptionId = 16, SortOrder = 3, IsActive = true },
                new StatusTransition { Id = 34, FromStatusOptionId = 9, ToStatusOptionId = 1, SortOrder = 4, IsActive = true },
                // Offer Preparation -> Next
                new StatusTransition { Id = 35, FromStatusOptionId = 15, ToStatusOptionId = 16, SortOrder = 1, IsActive = true },
                new StatusTransition { Id = 36, FromStatusOptionId = 15, ToStatusOptionId = 18, SortOrder = 2, IsActive = true },
                new StatusTransition { Id = 37, FromStatusOptionId = 15, ToStatusOptionId = 1, SortOrder = 3, IsActive = true },
                new StatusTransition { Id = 38, FromStatusOptionId = 15, ToStatusOptionId = 12, SortOrder = 4, IsActive = true },
                // Offer Extended -> Decisions
                new StatusTransition { Id = 39, FromStatusOptionId = 16, ToStatusOptionId = 17, SortOrder = 1, IsActive = true },
                new StatusTransition { Id = 40, FromStatusOptionId = 16, ToStatusOptionId = 18, SortOrder = 2, IsActive = true },
                new StatusTransition { Id = 41, FromStatusOptionId = 16, ToStatusOptionId = 1, SortOrder = 3, IsActive = true },
                new StatusTransition { Id = 42, FromStatusOptionId = 16, ToStatusOptionId = 12, SortOrder = 4, IsActive = true },
                // Offer Accepted -> Hired / Declined / Discontinued
                new StatusTransition { Id = 43, FromStatusOptionId = 17, ToStatusOptionId = 19, SortOrder = 1, IsActive = true },
                new StatusTransition { Id = 44, FromStatusOptionId = 17, ToStatusOptionId = 18, SortOrder = 2, IsActive = true },
                new StatusTransition { Id = 45, FromStatusOptionId = 17, ToStatusOptionId = 12, SortOrder = 3, IsActive = true },
                // Hired -> Discontinued
                new StatusTransition { Id = 46, FromStatusOptionId = 19, ToStatusOptionId = 12, SortOrder = 1, IsActive = true },
                // Offer Declined -> Retry Preparation or Reject / Discontinue
                new StatusTransition { Id = 47, FromStatusOptionId = 18, ToStatusOptionId = 15, SortOrder = 1, IsActive = true },
                new StatusTransition { Id = 48, FromStatusOptionId = 18, ToStatusOptionId = 1, SortOrder = 2, IsActive = true },
                new StatusTransition { Id = 49, FromStatusOptionId = 18, ToStatusOptionId = 12, SortOrder = 3, IsActive = true }
            );
        });

        modelBuilder.Entity<RoleAppliedOption>(e =>
        {
            e.HasKey(r => r.Id);
            e.Property(r => r.Name).HasMaxLength(200).IsRequired();
            e.Property(r => r.IsActive).HasDefaultValue(true);
            e.Property(r => r.Location).HasMaxLength(100);
            e.Property(r => r.Department).HasMaxLength(100);
            e.Property(r => r.Priority).HasMaxLength(20);
            e.HasIndex(r => r.Name).IsUnique();

            var seeded = new DateTime(2026, 06, 29, 0, 0, 0, DateTimeKind.Utc);
            var seededEnd = new DateTime(2027, 12, 31, 0, 0, 0, DateTimeKind.Utc); // open by default
            e.HasData(
                new RoleAppliedOption { Id = 1, Name = "Backend Engineer", SortOrder = 1, IsActive = true, EndDate = seededEnd, CreatedAt = seeded, UpdatedAt = seeded },
                new RoleAppliedOption { Id = 2, Name = "Frontend Engineer", SortOrder = 2, IsActive = true, EndDate = seededEnd, CreatedAt = seeded, UpdatedAt = seeded },
                new RoleAppliedOption { Id = 3, Name = "Full Stack Engineer", SortOrder = 3, IsActive = true, EndDate = seededEnd, CreatedAt = seeded, UpdatedAt = seeded },
                new RoleAppliedOption { Id = 4, Name = "Machine Learning Engineer", SortOrder = 4, IsActive = true, EndDate = seededEnd, CreatedAt = seeded, UpdatedAt = seeded },
                new RoleAppliedOption { Id = 5, Name = "DevOps Engineer", SortOrder = 5, IsActive = true, EndDate = seededEnd, CreatedAt = seeded, UpdatedAt = seeded },
                new RoleAppliedOption { Id = 6, Name = "QA Engineer", SortOrder = 6, IsActive = true, EndDate = seededEnd, CreatedAt = seeded, UpdatedAt = seeded }
            );
        });

        modelBuilder.Entity<RoleRecruiter>(e =>
        {
            e.HasKey(rr => new { rr.RoleAppliedOptionId, rr.UserId });
            e.HasOne(rr => rr.RoleAppliedOption)
             .WithMany(r => r.Recruiters)
             .HasForeignKey(rr => rr.RoleAppliedOptionId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(rr => rr.User)
             .WithMany()
             .HasForeignKey(rr => rr.UserId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CandidateSourceOption>(e =>
        {
            e.HasKey(s => s.Id);
            e.Property(s => s.Name).HasMaxLength(200).IsRequired();
            e.Property(s => s.IsActive).HasDefaultValue(true);
            e.HasIndex(s => s.Name).IsUnique();

            var seededSources = new DateTime(2026, 06, 29, 0, 0, 0, DateTimeKind.Utc);
            e.HasData(
                new CandidateSourceOption { Id = 1, Name = "Employee referral", SortOrder = 1, IsActive = true, CreatedAt = seededSources, UpdatedAt = seededSources },
                new CandidateSourceOption { Id = 2, Name = "Job board", SortOrder = 2, IsActive = true, CreatedAt = seededSources, UpdatedAt = seededSources },
                new CandidateSourceOption { Id = 3, Name = "LinkedIn", SortOrder = 3, IsActive = true, CreatedAt = seededSources, UpdatedAt = seededSources },
                new CandidateSourceOption { Id = 4, Name = "Recruitment agency", SortOrder = 4, IsActive = true, CreatedAt = seededSources, UpdatedAt = seededSources },
                new CandidateSourceOption { Id = 5, Name = "Careers page", SortOrder = 5, IsActive = true, CreatedAt = seededSources, UpdatedAt = seededSources },
                new CandidateSourceOption { Id = 6, Name = "Direct sourcing", SortOrder = 6, IsActive = true, CreatedAt = seededSources, UpdatedAt = seededSources },
                new CandidateSourceOption { Id = 7, Name = "Internal applicant", SortOrder = 7, IsActive = true, CreatedAt = seededSources, UpdatedAt = seededSources },
                new CandidateSourceOption { Id = 8, Name = "University or event", SortOrder = 8, IsActive = true, CreatedAt = seededSources, UpdatedAt = seededSources },
                new CandidateSourceOption { Id = 9, Name = "Other", SortOrder = 9, IsActive = true, CreatedAt = seededSources, UpdatedAt = seededSources }
            );
        });

        modelBuilder.Entity<SkillOption>(e =>
        {
            e.HasKey(s => s.Id);
            e.Property(s => s.Name).HasMaxLength(200).IsRequired();
            e.Property(s => s.IsActive).HasDefaultValue(true);
            e.HasIndex(s => s.Name).IsUnique();

            var seeded = new DateTime(2026, 06, 29, 0, 0, 0, DateTimeKind.Utc);
            e.HasData(
                new SkillOption { Id = 1, Name = "C#", SortOrder = 1, IsActive = true, CreatedAt = seeded, UpdatedAt = seeded },
                new SkillOption { Id = 2, Name = ".NET", SortOrder = 2, IsActive = true, CreatedAt = seeded, UpdatedAt = seeded },
                new SkillOption { Id = 3, Name = "React", SortOrder = 3, IsActive = true, CreatedAt = seeded, UpdatedAt = seeded },
                new SkillOption { Id = 4, Name = "TypeScript", SortOrder = 4, IsActive = true, CreatedAt = seeded, UpdatedAt = seeded },
                new SkillOption { Id = 5, Name = "SQL", SortOrder = 5, IsActive = true, CreatedAt = seeded, UpdatedAt = seeded },
                new SkillOption { Id = 6, Name = "Python", SortOrder = 6, IsActive = true, CreatedAt = seeded, UpdatedAt = seeded },
                new SkillOption { Id = 7, Name = "AWS", SortOrder = 7, IsActive = true, CreatedAt = seeded, UpdatedAt = seeded },
                new SkillOption { Id = 8, Name = "Docker", SortOrder = 8, IsActive = true, CreatedAt = seeded, UpdatedAt = seeded }
            );
        });

        modelBuilder.Entity<InterviewTypeOption>(e =>
        {
            e.HasKey(t => t.Id);
            e.Property(t => t.Name).HasMaxLength(200).IsRequired();
            e.Property(t => t.IsActive).HasDefaultValue(true);
            e.HasIndex(t => t.Name).IsUnique();

            var seededTypes = new DateTime(2026, 06, 29, 0, 0, 0, DateTimeKind.Utc);
            e.HasData(
                new InterviewTypeOption { Id = 1, Name = "Technical", SortOrder = 1, IsActive = true, CreatedAt = seededTypes, UpdatedAt = seededTypes },
                new InterviewTypeOption { Id = 2, Name = "HR", SortOrder = 2, IsActive = true, CreatedAt = seededTypes, UpdatedAt = seededTypes },
                new InterviewTypeOption { Id = 3, Name = "Managerial", SortOrder = 3, IsActive = true, CreatedAt = seededTypes, UpdatedAt = seededTypes },
                new InterviewTypeOption { Id = 4, Name = "1st Level", SortOrder = 4, IsActive = true, CreatedAt = seededTypes, UpdatedAt = seededTypes },
                new InterviewTypeOption { Id = 5, Name = "2nd Level", SortOrder = 5, IsActive = true, CreatedAt = seededTypes, UpdatedAt = seededTypes },
                new InterviewTypeOption { Id = 6, Name = "Final Round", SortOrder = 6, IsActive = true, CreatedAt = seededTypes, UpdatedAt = seededTypes }
            );
        });

        modelBuilder.Entity<JobOpeningOption>(e =>
        {
            e.HasKey(o => o.Id);
            e.Property(o => o.Kind).HasMaxLength(20).IsRequired();
            e.Property(o => o.Name).HasMaxLength(200).IsRequired();
            e.Property(o => o.IsActive).HasDefaultValue(true);
            e.HasIndex(o => new { o.Kind, o.Name }).IsUnique();

            var seededJob = new DateTime(2026, 10, 13, 0, 0, 0, DateTimeKind.Utc);
            JobOpeningOption Seed(int id, string kind, string name, int order) =>
                new() { Id = id, Kind = kind, Name = name, SortOrder = order, IsActive = true, CreatedAt = seededJob, UpdatedAt = seededJob };
            e.HasData(
                Seed(1, JobOpeningOptionKinds.Location, "Remote", 1),
                Seed(2, JobOpeningOptionKinds.Location, "Office", 2),
                Seed(3, JobOpeningOptionKinds.Location, "Hybrid", 3),
                Seed(4, JobOpeningOptionKinds.Location, "Contractual", 4),
                Seed(5, JobOpeningOptionKinds.Department, "Engineering", 1),
                Seed(6, JobOpeningOptionKinds.Department, "Admin", 2),
                Seed(7, JobOpeningOptionKinds.Department, "HR", 3),
                Seed(8, JobOpeningOptionKinds.Priority, "High", 1),
                Seed(9, JobOpeningOptionKinds.Priority, "Medium", 2),
                Seed(10, JobOpeningOptionKinds.Priority, "Low", 3)
            );
        });

        modelBuilder.Entity<InterviewTag>(e =>
        {
            e.HasKey(t => new { t.InterviewId, t.InterviewTypeOptionId });
            e.HasOne(t => t.Interview)
             .WithMany(i => i.Tags)
             .HasForeignKey(t => t.InterviewId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(t => t.InterviewTypeOption)
             .WithMany(o => o.Tags)
             .HasForeignKey(t => t.InterviewTypeOptionId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<User>(e =>
        {
            e.HasKey(u => u.Id);
            e.Property(u => u.Name).HasMaxLength(200).IsRequired();
            e.Property(u => u.Email).HasMaxLength(200).IsRequired();
            e.Property(u => u.PasswordHash).HasMaxLength(400).IsRequired();
            e.Property(u => u.IsActive).HasDefaultValue(true);
            e.HasIndex(u => u.Email).IsUnique();
            e.HasMany(u => u.Roles)
             .WithOne(r => r.User)
             .HasForeignKey(r => r.UserId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<UserRole>(e =>
        {
            e.HasKey(r => r.Id);
            e.Property(r => r.Role).HasMaxLength(50).IsRequired();
            e.HasIndex(r => new { r.UserId, r.Role }).IsUnique();
        });

        modelBuilder.Entity<CandidateSkill>(e =>
        {
            e.HasKey(cs => new { cs.CandidateId, cs.SkillOptionId });
            e.HasOne(cs => cs.Candidate)
             .WithMany(c => c.CandidateSkills)
             .HasForeignKey(cs => cs.CandidateId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(cs => cs.SkillOption)
             .WithMany(s => s.CandidateSkills)
             .HasForeignKey(cs => cs.SkillOptionId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Interview>(e =>
        {
            e.HasKey(i => i.Id);
            // Existing rows predate calendar invites — backfill them to the standard hour.
            e.Property(i => i.DurationMinutes).HasDefaultValue(60);
            e.HasOne(i => i.Candidate)
             .WithMany(c => c.Interviews)
             .HasForeignKey(i => i.CandidateId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(i => i.StatusHistory)
             .WithMany()
             .HasForeignKey(i => i.StatusHistoryId)
             .OnDelete(DeleteBehavior.SetNull);
            e.HasOne(i => i.CreatedByUser)
             .WithMany()
             .HasForeignKey(i => i.CreatedByUserId)
             .OnDelete(DeleteBehavior.SetNull);
            // Non-null default so existing rows backfill to Scheduled without a data migration.
            e.Property(i => i.Status).HasMaxLength(20).IsRequired().HasDefaultValue(InterviewStatuses.Scheduled);
            e.Property(i => i.CalendarSequence).HasDefaultValue(0);
            e.Property(i => i.Notes).HasMaxLength(4000);
            e.HasOne(i => i.UpdatedByUser)
             .WithMany()
             .HasForeignKey(i => i.UpdatedByUserId)
             .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<InterviewEvent>(e =>
        {
            e.HasKey(ev => ev.Id);
            e.Property(ev => ev.EventType).HasMaxLength(20).IsRequired();
            e.Property(ev => ev.Reason).HasMaxLength(1000);
            e.Property(ev => ev.ActorName).HasMaxLength(200).IsRequired();
            e.HasIndex(ev => new { ev.InterviewId, ev.CreatedAt });
            e.HasOne(ev => ev.Interview)
             .WithMany(i => i.Events)
             .HasForeignKey(ev => ev.InterviewId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(ev => ev.ActorUser)
             .WithMany()
             .HasForeignKey(ev => ev.ActorUserId)
             .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<EvaluationAccessGrant>(e =>
        {
            e.HasKey(g => g.Id);
            e.Property(g => g.Source).HasMaxLength(30).IsRequired();
            e.Property(g => g.Note).HasMaxLength(500);
            e.HasIndex(g => new { g.GranteeUserId, g.RevokedAt });
            e.HasIndex(g => g.CandidateId);
            e.HasOne(g => g.Candidate)
             .WithMany()
             .HasForeignKey(g => g.CandidateId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(g => g.Interview)
             .WithMany()
             .HasForeignKey(g => g.InterviewId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(g => g.GranteeUser)
             .WithMany()
             .HasForeignKey(g => g.GranteeUserId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(g => g.GrantedByUser)
             .WithMany()
             .HasForeignKey(g => g.GrantedByUserId)
             .OnDelete(DeleteBehavior.SetNull);
            e.HasOne(g => g.CreatedForInterview)
             .WithMany()
             .HasForeignKey(g => g.CreatedForInterviewId)
             .OnDelete(DeleteBehavior.SetNull);
            e.HasOne(g => g.RevokedByUser)
             .WithMany()
             .HasForeignKey(g => g.RevokedByUserId)
             .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<InterviewInterviewer>(e =>
        {
            e.HasKey(ii => new { ii.InterviewId, ii.UserId });
            e.HasOne(ii => ii.Interview)
             .WithMany(i => i.Interviewers)
             .HasForeignKey(ii => ii.InterviewId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(ii => ii.User)
             .WithMany()
             .HasForeignKey(ii => ii.UserId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<EvaluationReminder>(e =>
        {
            e.HasKey(r => new { r.InterviewId, r.UserId });
            e.HasOne(r => r.Interview)
             .WithMany()
             .HasForeignKey(r => r.InterviewId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(r => r.User)
             .WithMany()
             .HasForeignKey(r => r.UserId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<InterviewEvaluation>(e =>
        {
            e.HasKey(ev => ev.Id);
            e.Property(ev => ev.Recommendation).HasMaxLength(20);
            e.Property(ev => ev.RecommendationOther).HasMaxLength(1000);
            e.HasIndex(ev => new { ev.InterviewId, ev.InterviewerUserId }).IsUnique();
            e.HasOne(ev => ev.Interview)
             .WithMany(i => i.Evaluations)
             .HasForeignKey(ev => ev.InterviewId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(ev => ev.InterviewerUser)
             .WithMany()
             .HasForeignKey(ev => ev.InterviewerUserId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<InterviewEvaluationItem>(e =>
        {
            e.HasKey(it => it.Id);
            e.Property(it => it.CriterionKey).HasMaxLength(60).IsRequired();
            e.Property(it => it.Comment).HasMaxLength(1000);
            e.HasIndex(it => new { it.InterviewEvaluationId, it.CriterionKey }).IsUnique();
            e.HasOne(it => it.InterviewEvaluation)
             .WithMany(ev => ev.Items)
             .HasForeignKey(it => it.InterviewEvaluationId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Notification>(e =>
        {
            e.HasKey(n => n.Id);
            e.Property(n => n.Title).HasMaxLength(200).IsRequired();
            e.Property(n => n.Message).HasMaxLength(500).IsRequired();
            e.Property(n => n.LinkUrl).HasMaxLength(300);
            e.HasIndex(n => new { n.UserId, n.IsRead });
            e.HasOne(n => n.User)
             .WithMany()
             .HasForeignKey(n => n.UserId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Offer>(e =>
        {
            e.HasKey(o => o.Id);
            e.Property(o => o.JobTitle).HasMaxLength(200).IsRequired();
            e.Property(o => o.BaseSalary).HasPrecision(18, 2);
            e.Property(o => o.Currency).HasMaxLength(10).IsRequired();
            e.Property(o => o.Bonus).HasPrecision(18, 2);
            e.Property(o => o.Equity).HasMaxLength(200);
            e.Property(o => o.Notes).HasMaxLength(2000);
            // A concurrency token: an update of the offer (even terms only) is applied only if the status is still
            // what the request read, so editing or extending cannot race an approval, rejection or extension (#192).
            e.Property(o => o.Status).HasMaxLength(50).IsRequired().IsConcurrencyToken();
            e.Property(o => o.DeclineReason).HasMaxLength(1000);
            e.HasOne(o => o.Candidate)
             .WithMany(c => c.Offers)
             .HasForeignKey(o => o.CandidateId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(o => o.CreatedByUser)
             .WithMany()
             .HasForeignKey(o => o.CreatedByUserId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<OfferApproval>(e =>
        {
            e.HasKey(oa => oa.Id);
            e.Property(oa => oa.Status).HasMaxLength(50).IsRequired();
            e.Property(oa => oa.Comment).HasMaxLength(1000);
            e.HasOne(oa => oa.Offer)
             .WithMany(o => o.Approvals)
             .HasForeignKey(oa => oa.OfferId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(oa => oa.ApproverUser)
             .WithMany()
             .HasForeignKey(oa => oa.ApproverUserId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<EvaluationRubric>(e =>
        {
            e.HasKey(r => r.Id);
            e.Property(r => r.Name).HasMaxLength(200).IsRequired();
            e.Property(r => r.Description).HasMaxLength(1000);
            e.Property(r => r.IsDefault).HasDefaultValue(false);
            e.Property(r => r.IsActive).HasDefaultValue(true);
            e.HasMany(r => r.Criteria)
             .WithOne(c => c.EvaluationRubric)
             .HasForeignKey(c => c.EvaluationRubricId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasMany(r => r.RoleAppliedOptions)
             .WithOne(ro => ro.EvaluationRubric)
             .HasForeignKey(ro => ro.EvaluationRubricId)
             .OnDelete(DeleteBehavior.SetNull);

            var seeded = new DateTime(2026, 06, 29, 0, 0, 0, DateTimeKind.Utc);
            e.HasData(
                new EvaluationRubric
                {
                    Id = 1,
                    Name = "Standard 12-Criterion Rubric",
                    Description = "Default general-purpose evaluation rubric across 4 standard sections.",
                    IsDefault = true,
                    IsActive = true,
                    CreatedAt = seeded,
                    UpdatedAt = seeded
                }
            );
        });

        modelBuilder.Entity<RubricCriterion>(e =>
        {
            e.HasKey(c => c.Id);
            e.Property(c => c.SectionName).HasMaxLength(150).IsRequired();
            e.Property(c => c.Key).HasMaxLength(100).IsRequired();
            e.Property(c => c.Label).HasMaxLength(200).IsRequired();
            e.Property(c => c.Hint).HasMaxLength(500);
            e.Property(c => c.Weight).HasDefaultValue(1.0);
            e.HasIndex(c => new { c.EvaluationRubricId, c.Key }).IsUnique();

            e.HasData(
                new RubricCriterion { Id = 1, EvaluationRubricId = 1, SectionName = "Educational & Professional Background", Key = "RelevanceOfExperience", Label = "Relevance of Experience", Hint = "Does work history align with the JD?", Weight = 1.0, SortOrder = 1 },
                new RubricCriterion { Id = 2, EvaluationRubricId = 1, SectionName = "Educational & Professional Background", Key = "JobStabilityProgression", Label = "Job Stability & Progression", Hint = "History of growth and tenure", Weight = 1.0, SortOrder = 2 },
                new RubricCriterion { Id = 3, EvaluationRubricId = 1, SectionName = "Educational & Professional Background", Key = "EducationalBackground", Label = "Educational Background", Hint = "Degrees, certifications, training", Weight = 1.0, SortOrder = 3 },
                new RubricCriterion { Id = 4, EvaluationRubricId = 1, SectionName = "Technical Skills & Job Knowledge", Key = "CoreTechnicalCompetency", Label = "Core Technical Competency", Hint = "Subject matter expertise", Weight = 1.0, SortOrder = 4 },
                new RubricCriterion { Id = 5, EvaluationRubricId = 1, SectionName = "Technical Skills & Job Knowledge", Key = "ToolsSoftwareProficiency", Label = "Tools & Software Proficiency", Hint = "Familiarity with the necessary stack", Weight = 1.0, SortOrder = 5 },
                new RubricCriterion { Id = 6, EvaluationRubricId = 1, SectionName = "Technical Skills & Job Knowledge", Key = "ProblemSolvingSkills", Label = "Problem-Solving Skills", Hint = "Ability to troubleshoot and find solutions", Weight = 1.0, SortOrder = 6 },
                new RubricCriterion { Id = 7, EvaluationRubricId = 1, SectionName = "Soft Skills & Communication", Key = "CommunicationClarity", Label = "Communication Clarity", Hint = "Verbal and written articulation", Weight = 1.0, SortOrder = 7 },
                new RubricCriterion { Id = 8, EvaluationRubricId = 1, SectionName = "Soft Skills & Communication", Key = "ListeningSkills", Label = "Listening Skills", Hint = "Understands questions, attentive", Weight = 1.0, SortOrder = 8 },
                new RubricCriterion { Id = 9, EvaluationRubricId = 1, SectionName = "Soft Skills & Communication", Key = "AdaptabilityFlexibility", Label = "Adaptability & Flexibility", Hint = "Handling change or ambiguity", Weight = 1.0, SortOrder = 9 },
                new RubricCriterion { Id = 10, EvaluationRubricId = 1, SectionName = "Cultural Fit & Motivation", Key = "AlignmentWithCompanyValues", Label = "Alignment with Company Values", Hint = "Alignment with core principles", Weight = 1.0, SortOrder = 10 },
                new RubricCriterion { Id = 11, EvaluationRubricId = 1, SectionName = "Cultural Fit & Motivation", Key = "MotivationEnthusiasm", Label = "Motivation & Enthusiasm", Hint = "Interest in the role/company", Weight = 1.0, SortOrder = 11 },
                new RubricCriterion { Id = 12, EvaluationRubricId = 1, SectionName = "Cultural Fit & Motivation", Key = "TeamDynamics", Label = "Team Dynamics", Hint = "Collaborative vs. independent style", Weight = 1.0, SortOrder = 12 }
            );
        });

        modelBuilder.Entity<CandidateDraft>(e =>
        {
            e.HasKey(d => d.Id);
            e.Property(d => d.FullName).HasMaxLength(200);
            e.Property(d => d.Email).HasMaxLength(200);
            e.Property(d => d.Phone).HasMaxLength(50);
            e.Property(d => d.CurrentTitle).HasMaxLength(200);
            e.Property(d => d.RelevantExperience).HasMaxLength(100);
            e.Property(d => d.LinkedInUrl).HasMaxLength(500);
            e.Property(d => d.GithubUrl).HasMaxLength(500);
            e.Property(d => d.PortfolioUrl).HasMaxLength(500);
            e.Property(d => d.Location).HasMaxLength(200);
            e.Property(d => d.LeetCodeUrl).HasMaxLength(500);
            e.Property(d => d.CodeforcesUrl).HasMaxLength(500);
            e.Property(d => d.HackerRankUrl).HasMaxLength(500);
            e.Property(d => d.GitLabUrl).HasMaxLength(500);
            e.Property(d => d.OriginalFileName).HasMaxLength(255).IsRequired();
            e.Property(d => d.StoredFileName).HasMaxLength(255).IsRequired();
            e.Property(d => d.FileType).HasMaxLength(20).HasDefaultValue("PDF");
            e.Property(d => d.FileHash).HasMaxLength(64);
            e.Property(d => d.RawText).HasColumnType("longtext");
            e.Property(d => d.Status).HasMaxLength(50).HasDefaultValue("Pending");
            e.Property(d => d.BatchId).HasMaxLength(100);
            e.Property(d => d.BatchName).HasMaxLength(200);

            e.HasIndex(d => d.Status);
            e.HasIndex(d => d.BatchId);
            e.HasIndex(d => d.UploadedByUserId);
            e.HasIndex(d => d.CreatedAt);
            e.HasIndex(d => d.FileHash);

            e.HasOne(d => d.RoleAppliedOption)
             .WithMany()
             .HasForeignKey(d => d.RoleAppliedOptionId)
             .OnDelete(DeleteBehavior.SetNull);

            e.HasOne(d => d.SourceOption)
             .WithMany()
             .HasForeignKey(d => d.SourceOptionId)
             .OnDelete(DeleteBehavior.SetNull);

            e.HasOne(d => d.UploadedByUser)
             .WithMany()
             .HasForeignKey(d => d.UploadedByUserId)
             .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<CandidateEducation>(e =>
        {
            e.HasKey(ed => ed.Id);
            e.Property(ed => ed.Degree).HasMaxLength(200).IsRequired();
            e.Property(ed => ed.Institution).HasMaxLength(200).IsRequired();
            e.Property(ed => ed.GraduationYear).HasMaxLength(50);
            e.Property(ed => ed.Cgpa).HasMaxLength(50);
            e.HasIndex(ed => ed.CandidateId);
        });

        modelBuilder.Entity<CandidateExperience>(e =>
        {
            e.HasKey(ex => ex.Id);
            e.Property(ex => ex.JobTitle).HasMaxLength(200).IsRequired();
            e.Property(ex => ex.Company).HasMaxLength(200).IsRequired();
            e.Property(ex => ex.Duration).HasMaxLength(100);
            e.Property(ex => ex.Description).HasColumnType("text");
            e.HasIndex(ex => ex.CandidateId);
        });
    }
}
