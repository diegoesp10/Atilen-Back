using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Atilen.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CoachQualifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CoachQualifications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CoachId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Title = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Institution = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    StartYear = table.Column<int>(type: "int", nullable: true),
                    EndYear = table.Column<int>(type: "int", nullable: true),
                    InProgress = table.Column<bool>(type: "bit", nullable: false),
                    Details = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    IsPublic = table.Column<bool>(type: "bit", nullable: false),
                    ShowsDocument = table.Column<bool>(type: "bit", nullable: false),
                    Document_FileName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    Document_ContentType = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Document_SizeBytes = table.Column<long>(type: "bigint", nullable: true),
                    Document_StorageKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Document_UploadedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CoachQualifications", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CoachQualifications_Coaches_CoachId",
                        column: x => x.CoachId,
                        principalTable: "Coaches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "ErrorMessages",
                columns: new[] { "Code", "Language", "Message" },
                values: new object[,]
                {
                    { "qualification.document_format", "es", "Formato no admitido: sube un PDF o una imagen (JPG, PNG o WebP)." },
                    { "qualification.document_not_found", "es", "Esa titulación no tiene documento o quien la tiene no lo enseña." },
                    { "qualification.document_too_large", "es", "El documento puede ocupar como mucho 10 MB." },
                    { "qualification.invalid_kind", "es", "Tipo de titulación no válido." },
                    { "qualification.limit", "es", "Puedes tener como mucho {0} titulaciones: borra alguna antes de añadir otra." },
                    { "qualification.not_found", "es", "Esa titulación no existe o quien la tiene no la ha hecho pública." },
                    { "qualification.years", "es", "Revisa los años: van de {0} a este año (el de fin, si ya la tienes) y el de fin no puede ser anterior al de inicio." }
                });

            migrationBuilder.CreateIndex(
                name: "IX_CoachQualifications_CoachId",
                table: "CoachQualifications",
                column: "CoachId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CoachQualifications");

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "qualification.document_format", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "qualification.document_not_found", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "qualification.document_too_large", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "qualification.invalid_kind", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "qualification.limit", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "qualification.not_found", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "qualification.years", "es" });
        }
    }
}
