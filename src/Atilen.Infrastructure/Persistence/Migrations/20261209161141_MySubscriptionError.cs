using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Atilen.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MySubscriptionError : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "ErrorMessages",
                columns: new[] { "Code", "Language", "Message" },
                values: new object[] { "license.subscription_club_or_coach", "es", "«Mi suscripción» es de las cuentas de club y del cuerpo técnico." });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "license.subscription_club_or_coach", "es" });
        }
    }
}
