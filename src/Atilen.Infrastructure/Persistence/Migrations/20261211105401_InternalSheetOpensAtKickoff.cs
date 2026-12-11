using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Atilen.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InternalSheetOpensAtKickoff : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "sheet.match_not_played", "es" });

            migrationBuilder.InsertData(
                table: "ErrorMessages",
                columns: new[] { "Code", "Language", "Message" },
                values: new object[] { "sheet.match_not_started", "es", "El partido todavía no ha empezado: el acta interna se abre a su hora de inicio." });

            // Dos mensajes del catálogo que ninguna migración sembraba: las bases de antes los tienen y una nueva no
            // (ErrorMessagesSqlTests). Solo donde faltan, para no chocar con las que ya los tienen.
            migrationBuilder.Sql(
                """
                INSERT INTO ErrorMessages (Code, Language, Message)
                SELECT v.Code, v.Language, v.Message
                FROM (VALUES
                    (N'callup.player_injured', N'es', N'{0} está lesionado el día del partido: no puede ir convocado. Quítalo de la lista o, si ya está recuperado, dale el alta en su lesión.'),
                    (N'training.player_injured', N'es', N'{0} estaba lesionado ese día: no entrena, así que no se le pasa lista. Si ya estaba recuperado, corrige las fechas de su lesión o dale el alta.')
                ) AS v (Code, Language, Message)
                WHERE NOT EXISTS (SELECT 1 FROM ErrorMessages AS e WHERE e.Code = v.Code AND e.Language = v.Language);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "sheet.match_not_started", "es" });

            migrationBuilder.InsertData(
                table: "ErrorMessages",
                columns: new[] { "Code", "Language", "Message" },
                values: new object[] { "sheet.match_not_played", "es", "Solo se puede registrar el acta de partidos ya disputados." });
        }
    }
}
