using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Atilen.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SimpleRecovery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(DatabaseRecovery.ToSimple, suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(DatabaseRecovery.ToFull, suppressTransaction: true);
        }
    }
}
