using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Atilen.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class IncludedClubTeam : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // La licencia de club lleva un equipo: solo se pagan aparte los de más (AccountLicense.IncludedTeams).
            migrationBuilder.Sql("""
                UPDATE AccountLicenses
                SET Teams = CASE WHEN Teams > 0 THEN Teams - 1 ELSE 0 END,
                    NextTeams = CASE WHEN NextTeams > 0 THEN NextTeams - 1 WHEN NextTeams IS NULL THEN NULL ELSE 0 END
                WHERE ClubId IS NOT NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE AccountLicenses
                SET Teams = Teams + 1,
                    NextTeams = CASE WHEN NextTeams IS NULL THEN NULL ELSE NextTeams + 1 END
                WHERE ClubId IS NOT NULL;
                """);
        }
    }
}
