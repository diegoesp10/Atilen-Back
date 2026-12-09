using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Atilen.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TeamBilling : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Teams",
                table: "LicensePayments",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "StoragePacks",
                table: "ClubTeams",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "NextTeams",
                table: "AccountLicenses",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Teams",
                table: "AccountLicenses",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.UpdateData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "license.storage_packs_range", "es" },
                column: "Message",
                value: "Cada equipo puede tener entre 0 y {0} ampliaciones de espacio.");

            migrationBuilder.UpdateData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "license.storage_too_small", "es" },
                column: "Message",
                value: "Los vídeos de {0} ocupan {1} y su espacio se quedaría en {2}. Borra vídeos de ese equipo antes de reducirlo.");

            migrationBuilder.UpdateData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "video.club_storage_full", "es" },
                column: "Message",
                value: "El vídeo ocupa {0} y a {1} le quedan {2}. Borra vídeos de ese equipo que ya no necesitéis o pide al club que amplíe su espacio.");

            migrationBuilder.InsertData(
                table: "ErrorMessages",
                columns: new[] { "Code", "Language", "Message" },
                values: new object[,]
                {
                    { "license.teams_club_only", "es", "Los equipos van solo con la licencia de club." },
                    { "license.teams_renewal_required", "es", "Con la renovación cancelada no se pueden añadir equipos: reactiva la renovación de la licencia y vuelve a intentarlo." }
                });

            migrationBuilder.InsertData(
                table: "LicensePrices",
                columns: new[] { "Id", "Item", "MonthlyPriceCents", "SettingsId", "StripeMonthlyPriceId", "StripeYearlyPriceId", "YearlyPriceCents" },
                values: new object[] { new Guid("01a16f00-0000-7000-8000-000000000016"), "Team", 200, new Guid("01a16f00-0000-7000-8000-000000000001"), null, null, 2000 });

            // Cada licencia de club paga los equipos que tiene vinculados.
            migrationBuilder.Sql("""
                UPDATE l SET l.Teams = (SELECT COUNT(*) FROM ClubTeams ct WHERE ct.ClubId = l.ClubId)
                FROM AccountLicenses l
                WHERE l.ClubId IS NOT NULL;
                """);

            // El espacio pasa a ser de cada equipo: las ampliaciones que valían para el club pasan a su primer equipo.
            migrationBuilder.Sql("""
                UPDATE ct SET ct.StoragePacks = COALESCE(l.NextStoragePacks, l.StoragePacks)
                FROM ClubTeams ct
                JOIN AccountLicenses l ON l.ClubId = ct.ClubId
                WHERE ct.Id = (SELECT TOP 1 f.Id FROM ClubTeams f WHERE f.ClubId = ct.ClubId ORDER BY f.AddedAt, f.Id);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "license.teams_club_only", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "license.teams_renewal_required", "es" });

            migrationBuilder.DeleteData(
                table: "LicensePrices",
                keyColumn: "Id",
                keyValue: new Guid("01a16f00-0000-7000-8000-000000000016"));

            migrationBuilder.DropColumn(
                name: "Teams",
                table: "LicensePayments");

            migrationBuilder.DropColumn(
                name: "StoragePacks",
                table: "ClubTeams");

            migrationBuilder.DropColumn(
                name: "NextTeams",
                table: "AccountLicenses");

            migrationBuilder.DropColumn(
                name: "Teams",
                table: "AccountLicenses");

            migrationBuilder.UpdateData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "license.storage_packs_range", "es" },
                column: "Message",
                value: "Un club puede tener entre 0 y {0} ampliaciones de espacio.");

            migrationBuilder.UpdateData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "license.storage_too_small", "es" },
                column: "Message",
                value: "Los vídeos del club ocupan {0} y el espacio se quedaría en {1}. Borra vídeos antes de reducirlo.");

            migrationBuilder.UpdateData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "video.club_storage_full", "es" },
                column: "Message",
                value: "El vídeo ocupa {0} y al club le quedan {1} libres de {2}. Borra vídeos que ya no necesitéis o amplía el espacio desde la licencia del club.");
        }
    }
}
