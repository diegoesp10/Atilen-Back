using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Atilen.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MatchPreviewChecks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MatchPreviewChecks",
                columns: table => new
                {
                    MatchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompetitionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SeasonId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Matchday = table.Column<int>(type: "int", nullable: false),
                    KickoffAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    HomeTeamId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AwayTeamId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    HomeGoals = table.Column<int>(type: "int", nullable: false),
                    AwayGoals = table.Column<int>(type: "int", nullable: false),
                    Pick = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    PickProbability = table.Column<double>(type: "float", nullable: false),
                    MostLikelyScore = table.Column<string>(type: "nvarchar(7)", maxLength: 7, nullable: false),
                    Hit = table.Column<bool>(type: "bit", nullable: false),
                    ExactScore = table.Column<bool>(type: "bit", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MatchPreviewChecks", x => x.MatchId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MatchPreviewChecks_CompetitionId_SeasonId",
                table: "MatchPreviewChecks",
                columns: new[] { "CompetitionId", "SeasonId" });

            migrationBuilder.CreateIndex(
                name: "IX_MatchPreviewChecks_SeasonId_Matchday",
                table: "MatchPreviewChecks",
                columns: new[] { "SeasonId", "Matchday" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MatchPreviewChecks");
        }
    }
}
