using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Atilen.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HighlightCover : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Highlights_OwnerPlayerId",
                table: "Highlights");

            migrationBuilder.AddColumn<int>(
                name: "HighlightsPerAccount",
                table: "LicensingSettings",
                type: "int",
                nullable: false,
                defaultValue: 200);

            migrationBuilder.AddColumn<int>(
                name: "HighlightsPerPlayer",
                table: "LicensingSettings",
                type: "int",
                nullable: false,
                defaultValue: 10);

            migrationBuilder.AddColumn<Guid>(
                name: "CoveredByClubId",
                table: "Highlights",
                type: "uniqueidentifier",
                nullable: true);

            // Las que ya había las cubre el club del equipo del vídeo, como hasta ahora (contaban todas en su espacio).
            migrationBuilder.Sql(
                "UPDATE h SET h.CoveredByClubId = ct.ClubId FROM Highlights h " +
                "JOIN HighlightClips c ON c.Id = h.ClipId JOIN ClubTeams ct ON ct.TeamId = c.TeamId;");

            migrationBuilder.UpdateData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "highlight.no_recipients", "es" },
                column: "Message",
                value: "No le llega a ninguno de esos jugadores: no tienen cuenta en la app, ya la tienen o no les queda sitio.");

            migrationBuilder.InsertData(
                table: "ErrorMessages",
                columns: new[] { "Code", "Language", "Message" },
                values: new object[,]
                {
                    { "highlight.club_quota_full", "es", "Ya tienes las {0} jugadas que te cubre tu club: quita alguna o activa tu licencia para guardar hasta {1}." },
                    { "highlight.not_sendable", "es", "Esa jugada no se pudo preparar: no se puede mandar." }
                });

            migrationBuilder.UpdateData(
                table: "LicensingSettings",
                keyColumn: "Id",
                keyValue: new Guid("01a16f00-0000-7000-8000-000000000001"),
                columns: new[] { "HighlightsPerAccount", "HighlightsPerPlayer" },
                values: new object[] { 200, 10 });

            migrationBuilder.CreateIndex(
                name: "IX_Highlights_ClipId_CoveredByClubId",
                table: "Highlights",
                columns: new[] { "ClipId", "CoveredByClubId" });

            migrationBuilder.CreateIndex(
                name: "IX_Highlights_OwnerPlayerId_CoveredByClubId",
                table: "Highlights",
                columns: new[] { "OwnerPlayerId", "CoveredByClubId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Highlights_ClipId_CoveredByClubId",
                table: "Highlights");

            migrationBuilder.DropIndex(
                name: "IX_Highlights_OwnerPlayerId_CoveredByClubId",
                table: "Highlights");

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "highlight.club_quota_full", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "highlight.not_sendable", "es" });

            migrationBuilder.DropColumn(
                name: "HighlightsPerAccount",
                table: "LicensingSettings");

            migrationBuilder.DropColumn(
                name: "HighlightsPerPlayer",
                table: "LicensingSettings");

            migrationBuilder.DropColumn(
                name: "CoveredByClubId",
                table: "Highlights");

            migrationBuilder.UpdateData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "highlight.no_recipients", "es" },
                column: "Message",
                value: "Ninguno de esos jugadores tiene cuenta en la app o ya tiene esta jugada.");

            migrationBuilder.CreateIndex(
                name: "IX_Highlights_OwnerPlayerId",
                table: "Highlights",
                column: "OwnerPlayerId");
        }
    }
}
