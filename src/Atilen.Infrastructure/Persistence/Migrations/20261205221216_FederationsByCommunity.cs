using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Atilen.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FederationsByCommunity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Antes, un correo por ámbito (Territory); ahora, la Federación Nacional (Community a null) y una por comunidad
            // autónoma. Los que ya hay pasan a su sitio: el del ámbito nacional, a la nacional; el de cada ámbito autonómico,
            // a su comunidad por el nombre. Uno que no sea de ninguna comunidad no tiene adonde ir y se quita.
            migrationBuilder.AddColumn<string>(
                name: "Community",
                table: "FederationContacts",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE f SET f.[Community] = CASE WHEN t.[Kind] = 'National' THEN NULL ELSE m.[Community] END
                FROM [FederationContacts] f
                JOIN [Territories] t ON t.[Id] = f.[TerritoryId]
                LEFT JOIN (VALUES
                    (N'Andalucía', 'Andalucia'),
                    (N'Andalucia', 'Andalucia'),
                    (N'Aragón', 'Aragon'),
                    (N'Aragon', 'Aragon'),
                    (N'Asturias', 'Asturias'),
                    (N'Principado de Asturias', 'Asturias'),
                    (N'Islas Baleares', 'Baleares'),
                    (N'Illes Balears', 'Baleares'),
                    (N'Baleares', 'Baleares'),
                    (N'Canarias', 'Canarias'),
                    (N'Cantabria', 'Cantabria'),
                    (N'Castilla-La Mancha', 'CastillaLaMancha'),
                    (N'Castilla La Mancha', 'CastillaLaMancha'),
                    (N'Castilla y León', 'CastillaYLeon'),
                    (N'Castilla y Leon', 'CastillaYLeon'),
                    (N'Cataluña', 'Cataluna'),
                    (N'Catalunya', 'Cataluna'),
                    (N'Ceuta', 'Ceuta'),
                    (N'Comunidad Valenciana', 'ComunidadValenciana'),
                    (N'Comunitat Valenciana', 'ComunidadValenciana'),
                    (N'Extremadura', 'Extremadura'),
                    (N'Galicia', 'Galicia'),
                    (N'La Rioja', 'LaRioja'),
                    (N'Madrid', 'Madrid'),
                    (N'Comunidad de Madrid', 'Madrid'),
                    (N'Melilla', 'Melilla'),
                    (N'Murcia', 'Murcia'),
                    (N'Región de Murcia', 'Murcia'),
                    (N'Navarra', 'Navarra'),
                    (N'País Vasco', 'PaisVasco'),
                    (N'Pais Vasco', 'PaisVasco'),
                    (N'Euskadi', 'PaisVasco')
                ) m([Name], [Community]) ON m.[Name] = t.[Name];

                DELETE f FROM [FederationContacts] f
                LEFT JOIN [Territories] t ON t.[Id] = f.[TerritoryId]
                WHERE f.[Community] IS NULL AND (t.[Kind] IS NULL OR t.[Kind] <> 'National');

                WITH repeated AS (
                    SELECT ROW_NUMBER() OVER (PARTITION BY [Community] ORDER BY [UpdatedAt] DESC) AS n FROM [FederationContacts]
                )
                DELETE FROM repeated WHERE n > 1;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_FederationContacts_Territories_TerritoryId",
                table: "FederationContacts");

            migrationBuilder.DropIndex(
                name: "IX_FederationContacts_TerritoryId",
                table: "FederationContacts");

            migrationBuilder.DropColumn(
                name: "TerritoryId",
                table: "FederationContacts");

            migrationBuilder.CreateIndex(
                name: "IX_FederationContacts_Community",
                table: "FederationContacts",
                column: "Community",
                unique: true);

            migrationBuilder.AddColumn<string>(
                name: "Community",
                table: "Clubs",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "federation_contact.territory_not_found", "es" });

            migrationBuilder.InsertData(
                table: "ErrorMessages",
                columns: new[] { "Code", "Language", "Message" },
                values: new object[] { "federation.community_not_found", "es", "Esa comunidad autónoma no existe." });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // De vuelta: la nacional al ámbito nacional y cada comunidad al ámbito con su nombre, si existe; las demás se quitan.
            migrationBuilder.AddColumn<Guid>(
                name: "TerritoryId",
                table: "FederationContacts",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE f SET f.[TerritoryId] = CASE
                    WHEN f.[Community] IS NULL THEN '0b6f2a1e-7c34-4d8a-9f51-2e7d3c9a1b01'
                    ELSE (
                        SELECT TOP 1 t.[Id] FROM [Territories] t
                        JOIN (VALUES
                        (N'Andalucía', 'Andalucia'),
                        (N'Andalucia', 'Andalucia'),
                        (N'Aragón', 'Aragon'),
                        (N'Aragon', 'Aragon'),
                        (N'Asturias', 'Asturias'),
                        (N'Principado de Asturias', 'Asturias'),
                        (N'Islas Baleares', 'Baleares'),
                        (N'Illes Balears', 'Baleares'),
                        (N'Baleares', 'Baleares'),
                        (N'Canarias', 'Canarias'),
                        (N'Cantabria', 'Cantabria'),
                        (N'Castilla-La Mancha', 'CastillaLaMancha'),
                        (N'Castilla La Mancha', 'CastillaLaMancha'),
                        (N'Castilla y León', 'CastillaYLeon'),
                        (N'Castilla y Leon', 'CastillaYLeon'),
                        (N'Cataluña', 'Cataluna'),
                        (N'Catalunya', 'Cataluna'),
                        (N'Ceuta', 'Ceuta'),
                        (N'Comunidad Valenciana', 'ComunidadValenciana'),
                        (N'Comunitat Valenciana', 'ComunidadValenciana'),
                        (N'Extremadura', 'Extremadura'),
                        (N'Galicia', 'Galicia'),
                        (N'La Rioja', 'LaRioja'),
                        (N'Madrid', 'Madrid'),
                        (N'Comunidad de Madrid', 'Madrid'),
                        (N'Melilla', 'Melilla'),
                        (N'Murcia', 'Murcia'),
                        (N'Región de Murcia', 'Murcia'),
                        (N'Navarra', 'Navarra'),
                        (N'País Vasco', 'PaisVasco'),
                        (N'Pais Vasco', 'PaisVasco'),
                        (N'Euskadi', 'PaisVasco')
                        ) m([Name], [Community]) ON m.[Name] = t.[Name]
                        WHERE t.[Kind] = 'Regional' AND m.[Community] = f.[Community])
                    END
                FROM [FederationContacts] f;

                DELETE FROM [FederationContacts] WHERE [TerritoryId] IS NULL;

                WITH repeated AS (
                    SELECT ROW_NUMBER() OVER (PARTITION BY [TerritoryId] ORDER BY [UpdatedAt] DESC) AS n FROM [FederationContacts]
                )
                DELETE FROM repeated WHERE n > 1;
                """);

            migrationBuilder.DropIndex(
                name: "IX_FederationContacts_Community",
                table: "FederationContacts");

            migrationBuilder.DropColumn(
                name: "Community",
                table: "FederationContacts");

            migrationBuilder.AlterColumn<Guid>(
                name: "TerritoryId",
                table: "FederationContacts",
                type: "uniqueidentifier",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_FederationContacts_TerritoryId",
                table: "FederationContacts",
                column: "TerritoryId",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_FederationContacts_Territories_TerritoryId",
                table: "FederationContacts",
                column: "TerritoryId",
                principalTable: "Territories",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.DropColumn(
                name: "Community",
                table: "Clubs");

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "federation.community_not_found", "es" });

            migrationBuilder.InsertData(
                table: "ErrorMessages",
                columns: new[] { "Code", "Language", "Message" },
                values: new object[] { "federation_contact.territory_not_found", "es", "Ese ámbito no existe." });
        }
    }
}
