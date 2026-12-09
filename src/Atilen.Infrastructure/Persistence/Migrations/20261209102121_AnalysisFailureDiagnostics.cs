using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Atilen.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AnalysisFailureDiagnostics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FailureCause",
                table: "MatchVideoAnalyses",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "StagePausedBefore",
                table: "MatchVideoAnalyses",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "StageStartedAt",
                table: "MatchVideoAnalyses",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TimingsJson",
                table: "MatchVideoAnalyses",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            // Los que ya habían fallado no sabían decir por qué: cuentan como causa desconocida.
            migrationBuilder.Sql("UPDATE MatchVideoAnalyses SET FailureCause = 'Unknown' WHERE Status = 'Failed' OR Error IS NOT NULL");

            migrationBuilder.CreateTable(
                name: "MatchVideoAnalysisDiagnostics",
                columns: table => new
                {
                    AnalysisId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Attempt = table.Column<int>(type: "int", nullable: false),
                    CapturedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Text = table.Column<string>(type: "nvarchar(max)", maxLength: 262144, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MatchVideoAnalysisDiagnostics", x => x.AnalysisId);
                    table.ForeignKey(
                        name: "FK_MatchVideoAnalysisDiagnostics_MatchVideoAnalyses_AnalysisId",
                        column: x => x.AnalysisId,
                        principalTable: "MatchVideoAnalyses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MatchVideoAnalysisDiagnostics");

            migrationBuilder.DropColumn(
                name: "FailureCause",
                table: "MatchVideoAnalyses");

            migrationBuilder.DropColumn(
                name: "StagePausedBefore",
                table: "MatchVideoAnalyses");

            migrationBuilder.DropColumn(
                name: "StageStartedAt",
                table: "MatchVideoAnalyses");

            migrationBuilder.DropColumn(
                name: "TimingsJson",
                table: "MatchVideoAnalyses");
        }
    }
}
