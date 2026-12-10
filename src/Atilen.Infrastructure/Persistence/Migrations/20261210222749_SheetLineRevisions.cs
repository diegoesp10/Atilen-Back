using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Atilen.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SheetLineRevisions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Lo ya guardado empieza en la revisión 1, y una API anterior que añada líneas sin conocer la columna también.
            migrationBuilder.AddColumn<int>(
                name: "Revision",
                table: "TeamMatchStats",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "Revision",
                table: "PlayerMatchPerformances",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.InsertData(
                table: "ErrorMessages",
                columns: new[] { "Code", "Language", "Message" },
                values: new object[,]
                {
                    { "sheet.changed_meanwhile", "es", "Mientras tanto se ha guardado otra versión de {0}: revisa lo que hay ahora antes de guardar lo tuyo." },
                    { "team_stats.changed_meanwhile", "es", "Mientras tanto se han guardado otros datos del equipo de este partido: revisa lo que hay ahora antes de guardar lo tuyo." }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "sheet.changed_meanwhile", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "team_stats.changed_meanwhile", "es" });

            migrationBuilder.DropColumn(
                name: "Revision",
                table: "TeamMatchStats");

            migrationBuilder.DropColumn(
                name: "Revision",
                table: "PlayerMatchPerformances");
        }
    }
}
