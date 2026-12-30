using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Recruitment.Gorilla.API.Migrations
{
    /// <inheritdoc />
    public partial class AddCvFullTextSearch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "RawText",
                table: "CVFiles",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "RawText",
                table: "CandidateDrafts",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_CVFiles_RawText",
                table: "CVFiles",
                column: "RawText")
                .Annotation("MySql:FullTextIndex", true);

            migrationBuilder.CreateIndex(
                name: "IX_Candidates_Skills_Summary",
                table: "Candidates",
                columns: new[] { "Skills", "Summary" })
                .Annotation("MySql:FullTextIndex", true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CVFiles_RawText",
                table: "CVFiles");

            migrationBuilder.DropIndex(
                name: "IX_Candidates_Skills_Summary",
                table: "Candidates");

            migrationBuilder.DropColumn(
                name: "RawText",
                table: "CVFiles");

            migrationBuilder.DropColumn(
                name: "RawText",
                table: "CandidateDrafts");
        }
    }
}
