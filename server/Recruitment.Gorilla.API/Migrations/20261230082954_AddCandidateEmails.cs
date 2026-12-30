using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Recruitment.Gorilla.API.Migrations
{
    /// <inheritdoc />
    public partial class AddCandidateEmails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CandidateEmails",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    CandidateId = table.Column<int>(type: "int", nullable: false),
                    TemplateKey = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    ToEmail = table.Column<string>(type: "varchar(320)", maxLength: 320, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Subject = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Body = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Status = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    SentAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    OutboundEmailId = table.Column<long>(type: "bigint", nullable: true),
                    InterviewId = table.Column<int>(type: "int", nullable: true),
                    InterviewStartsAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    InterviewMinutes = table.Column<int>(type: "int", nullable: true),
                    SentByUserId = table.Column<int>(type: "int", nullable: true),
                    SentByName = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CandidateEmails", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CandidateEmails_Candidates_CandidateId",
                        column: x => x.CandidateId,
                        principalTable: "Candidates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CandidateEmails_OutboundEmails_OutboundEmailId",
                        column: x => x.OutboundEmailId,
                        principalTable: "OutboundEmails",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "CandidateEmailTemplates",
                columns: table => new
                {
                    Key = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Subject = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Body = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Enabled = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedByUserId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CandidateEmailTemplates", x => x.Key);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.InsertData(
                table: "CandidateEmailTemplates",
                columns: new[] { "Key", "Body", "Enabled", "Subject", "UpdatedAt", "UpdatedByUserId" },
                values: new object[,]
                {
                    { "ApplicationReceived", "Hi {{candidate_name}},\n\nThank you for applying for {{role_title}}. We have received your application and will review it.\n\nWe will contact you about the next step.\n\nKind regards,\nThe recruitment team", false, "We received your application", new DateTime(2026, 12, 30, 0, 0, 0, 0, DateTimeKind.Utc), null },
                    { "InterviewCancelled", "Hi {{candidate_name}},\n\nYour interview for {{role_title}} on {{interview_datetime}} has been cancelled. Please remove it from your calendar.\n\nWe will contact you if there is a new time.\n\nKind regards,\n{{recruiter_name}}", false, "Your interview has been cancelled", new DateTime(2026, 12, 30, 0, 0, 0, 0, DateTimeKind.Utc), null },
                    { "InterviewInvitation", "Hi {{candidate_name}},\n\nWe would like to invite you to an interview for {{role_title}}.\n\nWhen: {{interview_datetime}}\nLength: {{interview_duration}}\n\nThe attached calendar invite shows the time in your own time zone. If you cannot make it, reply to this email.\n\nKind regards,\n{{recruiter_name}}", false, "Interview invitation: {{role_title}}", new DateTime(2026, 12, 30, 0, 0, 0, 0, DateTimeKind.Utc), null },
                    { "Rejection", "Hi {{candidate_name}},\n\nThank you for your interest in {{role_title}} and for the time you gave us. We have decided not to move forward with your application.\n\nWe wish you all the best.\n\nKind regards,\nThe recruitment team", false, "Your application for {{role_title}}", new DateTime(2026, 12, 30, 0, 0, 0, 0, DateTimeKind.Utc), null },
                    { "StatusUpdate", "Hi {{candidate_name}},\n\nYour application for {{role_title}} has moved to: {{status}}.\n\nWe will contact you about the next step.\n\nKind regards,\n{{recruiter_name}}", false, "An update on your application", new DateTime(2026, 12, 30, 0, 0, 0, 0, DateTimeKind.Utc), null },
                    { "TechnicalAssessment", "Hi {{candidate_name}},\n\nThe next step for {{role_title}} is a technical assessment. Here are the details:\n\n{{task_details}}\n\nReply to this email if anything is unclear.\n\nKind regards,\n{{recruiter_name}}", false, "Your technical assessment", new DateTime(2026, 12, 30, 0, 0, 0, 0, DateTimeKind.Utc), null }
                });

            migrationBuilder.CreateIndex(
                name: "IX_CandidateEmails_CandidateId",
                table: "CandidateEmails",
                column: "CandidateId");

            migrationBuilder.CreateIndex(
                name: "IX_CandidateEmails_InterviewId",
                table: "CandidateEmails",
                column: "InterviewId");

            migrationBuilder.CreateIndex(
                name: "IX_CandidateEmails_OutboundEmailId",
                table: "CandidateEmails",
                column: "OutboundEmailId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CandidateEmails");

            migrationBuilder.DropTable(
                name: "CandidateEmailTemplates");
        }
    }
}
