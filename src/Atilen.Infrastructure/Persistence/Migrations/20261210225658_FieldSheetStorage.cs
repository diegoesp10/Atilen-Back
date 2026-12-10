using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Atilen.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FieldSheetStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "CookieDefinitions",
                keyColumn: "Id",
                keyValue: new Guid("01a16f00-0000-7000-8000-000000000120"),
                columns: new[] { "Duration", "Purpose" },
                values: new object[] { "Hasta que borres los datos del sitio; lo del campo, hasta quitar el acta o salir de tu cuenta", "Programa de la web que el navegador deja instalado: permite añadir Atilen a la pantalla de inicio como una app, abrirla sin conexión con un acta preparada para el campo y recibir las notificaciones que actives. Solo guarda la página que sale cuando no hay conexión y, si preparas un acta para el campo, los archivos de la app (código, estilos e iconos); no guarda datos tuyos ni lo que haces." });

            migrationBuilder.InsertData(
                table: "CookieDefinitions",
                columns: new[] { "Id", "Category", "Duration", "Name", "Provider", "Purpose", "SortOrder", "Storage" },
                values: new object[] { new Guid("01a16f00-0000-7000-8000-000000000122"), "Necessary", "Lo apuntado, hasta que llega o lo descartas; la copia, hasta quitarla o salir de tu cuenta", "tt.sheet.*", "Atilen", "En el acta interna de un partido (cuerpo técnico): lo que apuntas mientras no se ha guardado o no hay cobertura, para mandarlo en cuanto vuelva y no perderlo si se cierra la página, y la copia del acta para abrirla sin conexión (al prepararla para el campo o, sin prepararla, solo mientras quede algo por enviar). Es de la cuenta que la escribe: otra que entre en el mismo navegador no la ve.", 85, "LocalStorage" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "CookieDefinitions",
                keyColumn: "Id",
                keyValue: new Guid("01a16f00-0000-7000-8000-000000000122"));

            migrationBuilder.UpdateData(
                table: "CookieDefinitions",
                keyColumn: "Id",
                keyValue: new Guid("01a16f00-0000-7000-8000-000000000120"),
                columns: new[] { "Duration", "Purpose" },
                values: new object[] { "Hasta que borres los datos del sitio en tu navegador", "Programa de la web que el navegador deja instalado: permite añadir Atilen a la pantalla de inicio como una app y recibir las notificaciones que actives. Solo guarda la página que sale cuando no hay conexión; no guarda datos tuyos ni lo que haces." });
        }
    }
}
