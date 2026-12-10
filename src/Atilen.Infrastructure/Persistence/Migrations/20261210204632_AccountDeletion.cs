using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Atilen.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AccountDeletion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Clubs_NormalizedName",
                table: "Clubs");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ClosedAt",
                table: "Squads",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DeletedAt",
                table: "Players",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SentByCoachId",
                table: "Highlights",
                type: "uniqueidentifier",
                nullable: true);

            // Las jugadas ya mandadas: su técnico es el dueño de la copia original del mismo recorte, con ese nombre.
            migrationBuilder.Sql(
                """
                UPDATE sent SET SentByCoachId = source.OwnerCoachId
                FROM Highlights AS sent
                CROSS APPLY (
                    SELECT TOP (1) original.OwnerCoachId
                    FROM Highlights AS original
                    JOIN Coaches AS coach ON coach.Id = original.OwnerCoachId
                    WHERE original.ClipId = sent.ClipId AND coach.DisplayName = sent.SentByName
                ) AS source
                WHERE sent.Origin = 'Sent' AND sent.SentByCoachId IS NULL;
                """);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DeletedAt",
                table: "Coaches",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ClosedAt",
                table: "Clubs",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "AccountDeletions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlayerId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CoachId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ClubId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RequestedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    DueAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CancelledAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CompletedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccountDeletions", x => x.Id);
                    table.CheckConstraint("CK_AccountDeletions_Profile", "([PlayerId] IS NOT NULL AND [CoachId] IS NULL AND [ClubId] IS NULL) OR ([PlayerId] IS NULL AND [CoachId] IS NOT NULL AND [ClubId] IS NULL) OR ([PlayerId] IS NULL AND [CoachId] IS NULL AND [ClubId] IS NOT NULL)");
                });

            migrationBuilder.InsertData(
                table: "ErrorMessages",
                columns: new[] { "Code", "Language", "Message" },
                values: new object[,]
                {
                    { "privacy.deletion_balance", "es", "El club tiene {0} de saldo sin cobrar: pide el cobro en «Pases», pestaña «Cobros», antes de darte de baja." },
                    { "privacy.deletion_payout_open", "es", "Hay un cobro del club de camino al banco: podrás darte de baja cuando llegue." },
                    { "privacy.deletion_pending", "es", "Tu cuenta está pendiente de baja: se borrará el {0}. Si quieres seguir usándola, cancela la baja." },
                    { "privacy.no_deletion_pending", "es", "Tu cuenta no tiene ninguna baja pendiente." }
                });

            migrationBuilder.CreateIndex(
                name: "IX_Highlights_SentByCoachId",
                table: "Highlights",
                column: "SentByCoachId");

            migrationBuilder.CreateIndex(
                name: "IX_Clubs_NormalizedName",
                table: "Clubs",
                column: "NormalizedName",
                unique: true,
                filter: "[ClosedAt] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AccountDeletions_DueAt",
                table: "AccountDeletions",
                column: "DueAt",
                filter: "[CancelledAt] IS NULL AND [CompletedAt] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AccountDeletions_UserId",
                table: "AccountDeletions",
                column: "UserId",
                unique: true,
                filter: "[CancelledAt] IS NULL AND [CompletedAt] IS NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_Highlights_Coaches_SentByCoachId",
                table: "Highlights",
                column: "SentByCoachId",
                principalTable: "Coaches",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Highlights_Coaches_SentByCoachId",
                table: "Highlights");

            migrationBuilder.DropTable(
                name: "AccountDeletions");

            migrationBuilder.DropIndex(
                name: "IX_Highlights_SentByCoachId",
                table: "Highlights");

            migrationBuilder.DropIndex(
                name: "IX_Clubs_NormalizedName",
                table: "Clubs");

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "privacy.deletion_balance", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "privacy.deletion_payout_open", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "privacy.deletion_pending", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "privacy.no_deletion_pending", "es" });

            migrationBuilder.DropColumn(
                name: "ClosedAt",
                table: "Squads");

            migrationBuilder.DropColumn(
                name: "DeletedAt",
                table: "Players");

            migrationBuilder.DropColumn(
                name: "SentByCoachId",
                table: "Highlights");

            migrationBuilder.DropColumn(
                name: "DeletedAt",
                table: "Coaches");

            migrationBuilder.DropColumn(
                name: "ClosedAt",
                table: "Clubs");

            migrationBuilder.CreateIndex(
                name: "IX_Clubs_NormalizedName",
                table: "Clubs",
                column: "NormalizedName",
                unique: true);
        }
    }
}
