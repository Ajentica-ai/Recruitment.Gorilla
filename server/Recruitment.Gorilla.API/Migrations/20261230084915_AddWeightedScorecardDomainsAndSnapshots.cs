using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Recruitment.Gorilla.API.Migrations
{
    /// <inheritdoc />
    public partial class AddWeightedScorecardDomainsAndSnapshots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Before any change: MySQL cannot roll back a schema change, so a migration that is going to fail must fail here.
            // Shortening a key would cut it off from every rating stored under it, so an admin has to rename it instead.
            migrationBuilder.Sql("DROP PROCEDURE IF EXISTS RG165_CheckCriterionKeys;");
            migrationBuilder.Sql("""
                CREATE PROCEDURE RG165_CheckCriterionKeys()
                BEGIN
                    IF EXISTS (SELECT 1 FROM RubricCriteria WHERE CHAR_LENGTH(`Key`) > 60) THEN
                        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT =
                            'A rubric criterion key is longer than 60 characters. Shorten it in RubricCriteria, then run the migration again.';
                    END IF;
                END;
                """);
            migrationBuilder.Sql("CALL RG165_CheckCriterionKeys();");
            migrationBuilder.Sql("DROP PROCEDURE RG165_CheckCriterionKeys;");

            migrationBuilder.AddColumn<string>(
                name: "ComputedBand",
                table: "InterviewEvaluations",
                type: "varchar(60)",
                maxLength: 60,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<decimal>(
                name: "ComputedScore",
                table: "InterviewEvaluations",
                type: "decimal(4,1)",
                precision: 4,
                scale: 1,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Concerns",
                table: "InterviewEvaluations",
                type: "varchar(2000)",
                maxLength: 2000,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<int>(
                name: "EvaluationRubricId",
                table: "InterviewEvaluations",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "GatesPassed",
                table: "InterviewEvaluations",
                type: "tinyint(1)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NextSteps",
                table: "InterviewEvaluations",
                type: "varchar(2000)",
                maxLength: 2000,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "RedFlags",
                table: "InterviewEvaluations",
                type: "varchar(2000)",
                maxLength: 2000,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "ScorecardSnapshotJson",
                table: "InterviewEvaluations",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<DateTime>(
                name: "ScoredAt",
                table: "InterviewEvaluations",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SnapshotVersion",
                table: "InterviewEvaluations",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Strengths",
                table: "InterviewEvaluations",
                type: "varchar(2000)",
                maxLength: 2000,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<decimal>(
                name: "HiringBar",
                table: "EvaluationRubrics",
                type: "decimal(3,2)",
                precision: 3,
                scale: 2,
                nullable: false,
                defaultValue: 3.0m);

            migrationBuilder.AddColumn<decimal>(
                name: "StrongThreshold",
                table: "EvaluationRubrics",
                type: "decimal(3,2)",
                precision: 3,
                scale: 2,
                nullable: false,
                defaultValue: 3.75m);

            migrationBuilder.CreateTable(
                name: "RubricBands",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    EvaluationRubricId = table.Column<int>(type: "int", nullable: false),
                    Label = table.Column<string>(type: "varchar(60)", maxLength: 60, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    MinScore = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsGateFailureCap = table.Column<bool>(type: "tinyint(1)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RubricBands", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RubricBands_EvaluationRubrics_EvaluationRubricId",
                        column: x => x.EvaluationRubricId,
                        principalTable: "EvaluationRubrics",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "RubricDomains",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    EvaluationRubricId = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "varchar(150)", maxLength: 150, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Weight = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    GateMinAverage = table.Column<decimal>(type: "decimal(3,2)", precision: 3, scale: 2, nullable: true),
                    GateLabel = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RubricDomains", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RubricDomains_EvaluationRubrics_EvaluationRubricId",
                        column: x => x.EvaluationRubricId,
                        principalTable: "EvaluationRubrics",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            // ----- Data, by hand (#165) -----
            // Works on whatever rubrics exist. The default rubric's original rows cannot be assumed: saving a rubric used
            // to delete and recreate its criteria, and a rubric can be deleted.

            migrationBuilder.AddColumn<int>(
                name: "RubricDomainId", table: "RubricCriteria", type: "int", nullable: true);

            // Each section becomes a domain with an even share of 100, in the order the sections appeared. The old
            // per-criterion weights are not used: nothing ever read them. What rounding leaves over goes to the first
            // domain, so three sections get 33.34, 33.33 and 33.33.
            migrationBuilder.Sql("""
                INSERT INTO RubricDomains (EvaluationRubricId, Name, Weight, SortOrder)
                SELECT s.EvaluationRubricId, s.Name,
                       ROUND(100 / s.Sections, 2) + IF(s.Position = 1, 100 - ROUND(100 / s.Sections, 2) * s.Sections, 0),
                       s.Position
                FROM (
                    SELECT g.EvaluationRubricId, g.Name,
                           ROW_NUMBER() OVER (PARTITION BY g.EvaluationRubricId ORDER BY g.FirstOrder, g.FirstId) AS Position,
                           COUNT(*) OVER (PARTITION BY g.EvaluationRubricId) AS Sections
                    FROM (
                        SELECT EvaluationRubricId, COALESCE(NULLIF(TRIM(SectionName), ''), 'General') AS Name,
                               MIN(SortOrder) AS FirstOrder, MIN(Id) AS FirstId
                        FROM RubricCriteria
                        GROUP BY EvaluationRubricId, COALESCE(NULLIF(TRIM(SectionName), ''), 'General')
                    ) g
                ) s
                ORDER BY s.EvaluationRubricId, s.Position;
                """);

            migrationBuilder.Sql("""
                UPDATE RubricCriteria c
                JOIN RubricDomains d ON d.EvaluationRubricId = c.EvaluationRubricId
                    AND d.Name = COALESCE(NULLIF(TRIM(c.SectionName), ''), 'General')
                SET c.RubricDomainId = d.Id;
                """);

            // The same bands as RubricBand.Defaults().
            migrationBuilder.Sql("""
                INSERT INTO RubricBands (EvaluationRubricId, Label, MinScore, SortOrder, IsGateFailureCap)
                SELECT r.Id, b.Label, b.MinScore, b.SortOrder, b.IsCap
                FROM EvaluationRubrics r
                CROSS JOIN (
                    SELECT 'Strong Hire' AS Label, 80 AS MinScore, 1 AS SortOrder, 0 AS IsCap
                    UNION ALL SELECT 'Hire', 70, 2, 0
                    UNION ALL SELECT 'Lean Hire', 60, 3, 1
                    UNION ALL SELECT 'Lean No Hire', 50, 4, 0
                    UNION ALL SELECT 'No Hire', 0, 5, 0
                ) b
                ORDER BY r.Id, b.SortOrder;
                """);

            // Fails if a criterion somehow has no domain, before the section names are dropped.
            migrationBuilder.AlterColumn<int>(
                name: "RubricDomainId", table: "RubricCriteria", type: "int", nullable: false, oldClrType: typeof(int), oldType: "int", oldNullable: true);

            migrationBuilder.DropColumn(
                name: "SectionName",
                table: "RubricCriteria");

            migrationBuilder.DropColumn(
                name: "Weight",
                table: "RubricCriteria");

            migrationBuilder.AlterColumn<string>(
                name: "Key",
                table: "RubricCriteria",
                type: "varchar(60)",
                maxLength: 60,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "varchar(100)",
                oldMaxLength: 100)
                .Annotation("MySql:CharSet", "utf8mb4")
                .OldAnnotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_RubricCriteria_RubricDomainId",
                table: "RubricCriteria",
                column: "RubricDomainId");

            migrationBuilder.CreateIndex(
                name: "IX_InterviewEvaluations_ComputedScore",
                table: "InterviewEvaluations",
                column: "ComputedScore");

            migrationBuilder.CreateIndex(
                name: "IX_InterviewEvaluations_EvaluationRubricId",
                table: "InterviewEvaluations",
                column: "EvaluationRubricId");

            migrationBuilder.CreateIndex(
                name: "IX_RubricBands_EvaluationRubricId",
                table: "RubricBands",
                column: "EvaluationRubricId");

            migrationBuilder.CreateIndex(
                name: "IX_RubricDomains_EvaluationRubricId",
                table: "RubricDomains",
                column: "EvaluationRubricId");

            migrationBuilder.AddForeignKey(
                name: "FK_InterviewEvaluations_EvaluationRubrics_EvaluationRubricId",
                table: "InterviewEvaluations",
                column: "EvaluationRubricId",
                principalTable: "EvaluationRubrics",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_RubricCriteria_RubricDomains_RubricDomainId",
                table: "RubricCriteria",
                column: "RubricDomainId",
                principalTable: "RubricDomains",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_InterviewEvaluations_EvaluationRubrics_EvaluationRubricId",
                table: "InterviewEvaluations");

            migrationBuilder.AddColumn<string>(
                name: "SectionName",
                table: "RubricCriteria",
                type: "varchar(150)",
                maxLength: 150,
                nullable: false,
                defaultValue: "")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.Sql("""
                UPDATE RubricCriteria c
                JOIN RubricDomains d ON d.Id = c.RubricDomainId
                SET c.SectionName = d.Name;
                """);

            // The order was one sequence across the rubric, and is now per domain.
            migrationBuilder.Sql("""
                UPDATE RubricCriteria c
                JOIN (
                    SELECT x.Id, ROW_NUMBER() OVER (PARTITION BY x.EvaluationRubricId ORDER BY d.SortOrder, x.SortOrder, x.Id) AS Position
                    FROM RubricCriteria x JOIN RubricDomains d ON d.Id = x.RubricDomainId
                ) o ON o.Id = c.Id
                SET c.SortOrder = o.Position;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_RubricCriteria_RubricDomains_RubricDomainId",
                table: "RubricCriteria");

            migrationBuilder.DropTable(
                name: "RubricBands");

            migrationBuilder.DropTable(
                name: "RubricDomains");

            migrationBuilder.DropIndex(
                name: "IX_RubricCriteria_RubricDomainId",
                table: "RubricCriteria");

            migrationBuilder.DropIndex(
                name: "IX_InterviewEvaluations_ComputedScore",
                table: "InterviewEvaluations");

            migrationBuilder.DropIndex(
                name: "IX_InterviewEvaluations_EvaluationRubricId",
                table: "InterviewEvaluations");

            migrationBuilder.DropColumn(
                name: "RubricDomainId",
                table: "RubricCriteria");

            migrationBuilder.DropColumn(
                name: "ComputedBand",
                table: "InterviewEvaluations");

            migrationBuilder.DropColumn(
                name: "ComputedScore",
                table: "InterviewEvaluations");

            migrationBuilder.DropColumn(
                name: "Concerns",
                table: "InterviewEvaluations");

            migrationBuilder.DropColumn(
                name: "EvaluationRubricId",
                table: "InterviewEvaluations");

            migrationBuilder.DropColumn(
                name: "GatesPassed",
                table: "InterviewEvaluations");

            migrationBuilder.DropColumn(
                name: "NextSteps",
                table: "InterviewEvaluations");

            migrationBuilder.DropColumn(
                name: "RedFlags",
                table: "InterviewEvaluations");

            migrationBuilder.DropColumn(
                name: "ScorecardSnapshotJson",
                table: "InterviewEvaluations");

            migrationBuilder.DropColumn(
                name: "ScoredAt",
                table: "InterviewEvaluations");

            migrationBuilder.DropColumn(
                name: "SnapshotVersion",
                table: "InterviewEvaluations");

            migrationBuilder.DropColumn(
                name: "Strengths",
                table: "InterviewEvaluations");

            migrationBuilder.DropColumn(
                name: "HiringBar",
                table: "EvaluationRubrics");

            migrationBuilder.DropColumn(
                name: "StrongThreshold",
                table: "EvaluationRubrics");

            migrationBuilder.AlterColumn<string>(
                name: "Key",
                table: "RubricCriteria",
                type: "varchar(100)",
                maxLength: 100,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "varchar(60)",
                oldMaxLength: 60)
                .Annotation("MySql:CharSet", "utf8mb4")
                .OldAnnotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<double>(
                name: "Weight",
                table: "RubricCriteria",
                type: "double",
                nullable: false,
                defaultValue: 1.0);

        }
    }
}
