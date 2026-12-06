using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Atilen.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ClubSocialLinks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Social_Facebook",
                table: "Clubs",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Social_Instagram",
                table: "Clubs",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Social_TikTok",
                table: "Clubs",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Social_Website",
                table: "Clubs",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Social_X",
                table: "Clubs",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Social_YouTube",
                table: "Clubs",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.InsertData(
                table: "ErrorMessages",
                columns: new[] { "Code", "Language", "Message" },
                values: new object[,]
                {
                    { "club.social_link_https", "es", "La dirección de {0} tiene que empezar por https://." },
                    { "club.social_link_invalid", "es", "Eso no es un perfil de {0}: pega el enlace de vuestro perfil (https://…) o escribe solo el usuario." },
                    { "club.website_invalid", "es", "La web del club no es válida: escribe una dirección como https://www.tuclub.es." }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "club.social_link_https", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "club.social_link_invalid", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "club.website_invalid", "es" });

            migrationBuilder.DropColumn(
                name: "Social_Facebook",
                table: "Clubs");

            migrationBuilder.DropColumn(
                name: "Social_Instagram",
                table: "Clubs");

            migrationBuilder.DropColumn(
                name: "Social_TikTok",
                table: "Clubs");

            migrationBuilder.DropColumn(
                name: "Social_Website",
                table: "Clubs");

            migrationBuilder.DropColumn(
                name: "Social_X",
                table: "Clubs");

            migrationBuilder.DropColumn(
                name: "Social_YouTube",
                table: "Clubs");
        }
    }
}
