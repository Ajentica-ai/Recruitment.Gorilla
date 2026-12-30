using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Recruitment.Gorilla.API.Migrations
{
    /// <inheritdoc />
    public partial class AddHotColumnIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_RefreshTokens_Username",
                table: "RefreshTokens",
                column: "Username");

            migrationBuilder.CreateIndex(
                name: "IX_CVFiles_StoredFileName",
                table: "CVFiles",
                column: "StoredFileName");

            migrationBuilder.CreateIndex(
                name: "IX_Candidates_CreatedAt",
                table: "Candidates",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_Candidates_CurrentStatus",
                table: "Candidates",
                column: "CurrentStatus");

            migrationBuilder.CreateIndex(
                name: "IX_Candidates_Email",
                table: "Candidates",
                column: "Email");

            migrationBuilder.CreateIndex(
                name: "IX_CandidateDrafts_StoredFileName",
                table: "CandidateDrafts",
                column: "StoredFileName");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_RefreshTokens_Username",
                table: "RefreshTokens");

            migrationBuilder.DropIndex(
                name: "IX_CVFiles_StoredFileName",
                table: "CVFiles");

            migrationBuilder.DropIndex(
                name: "IX_Candidates_CreatedAt",
                table: "Candidates");

            migrationBuilder.DropIndex(
                name: "IX_Candidates_CurrentStatus",
                table: "Candidates");

            migrationBuilder.DropIndex(
                name: "IX_Candidates_Email",
                table: "Candidates");

            migrationBuilder.DropIndex(
                name: "IX_CandidateDrafts_StoredFileName",
                table: "CandidateDrafts");
        }
    }
}
