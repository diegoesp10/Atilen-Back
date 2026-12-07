using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Atilen.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SquadPlayerSource : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Source",
                table: "SquadPlayers",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Manual");

            // Las que ya había: con ficha publicada entraron con la plantilla del equipo; las demás, a mano.
            migrationBuilder.Sql("UPDATE [SquadPlayers] SET [Source] = 'PublishedRoster' WHERE [RosterEntryId] IS NOT NULL;");

            migrationBuilder.InsertData(
                table: "ErrorMessages",
                columns: new[] { "Code", "Language", "Message" },
                values: new object[,]
                {
                    { "federation_roster.busy", "es", "La web de la federación no deja consultar más por ahora: vuelve a intentarlo a partir de {0}." },
                    { "federation_roster.no_source", "es", "Todavía no podemos traer las fichas de la federación de {0}." },
                    { "federation_roster.not_listed", "es", "«{0}» no está entre las fichas que publica la federación para tu equipo." },
                    { "federation_roster.not_published", "es", "La federación de {0} no publica las fichas de los equipos de {1}." },
                    { "federation_roster.past_season", "es", "La federación solo publica las fichas de la temporada en curso, y esta plantilla es de otra." },
                    { "federation_roster.team_not_found", "es", "La web de la federación de {0} no tiene la ficha de tu equipo." },
                    { "federation_roster.team_not_linked", "es", "Tu equipo todavía no está enlazado con la web de la federación de {0}: se enlaza solo cuando se descarga el acta de uno de sus partidos." },
                    { "federation_roster.unreachable", "es", "No se ha podido leer la web de la federación: vuelve a intentarlo dentro de un rato." }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "federation_roster.busy", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "federation_roster.no_source", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "federation_roster.not_listed", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "federation_roster.not_published", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "federation_roster.past_season", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "federation_roster.team_not_found", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "federation_roster.team_not_linked", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "federation_roster.unreachable", "es" });

            migrationBuilder.DropColumn(
                name: "Source",
                table: "SquadPlayers");
        }
    }
}
