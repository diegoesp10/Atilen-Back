using Atilen.Domain.Common.Errors;
using Atilen.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Atilen.Application.Tests;

// Los mensajes de error se siembran con las migraciones (HasData). Si una se genera contra una instantánea que ya tenía
// el cambio, sale vacía y EfModelTests no lo ve: el modelo coincide con la instantánea, pero la base se queda con los
// mensajes de antes (11-12-2026, al cambiar sheet.match_not_played por sheet.match_not_started; así faltaban también
// callup.player_injured y training.player_injured en toda base nueva).
public class ErrorMessagesSqlTests
{
    [LocalSqlFact]
    public async Task The_migrations_leave_exactly_the_error_catalog_in_the_database()
    {
        // Base creada solo para esta prueba; nunca usa ni borra la base de desarrollo.
        var database = $"Atilen_ErrorMessages_{Guid.NewGuid():N}";
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(
            $"Server=localhost;Database={database};Integrated Security=True;TrustServerCertificate=True;Connect Timeout=10").Options;
        await using var db = new AppDbContext(options);
        try
        {
            await db.Database.MigrateAsync();

            var stored = await db.ErrorMessages.AsNoTracking()
                .Select(m => new { m.Code, m.Language, m.Message })
                .ToListAsync();
            var expected = ErrorCatalog.Messages.Select(m => new { m.Code, m.Language, m.Message });

            Assert.Equal(
                expected.OrderBy(m => m.Code, StringComparer.Ordinal).ThenBy(m => m.Language, StringComparer.Ordinal),
                stored.OrderBy(m => m.Code, StringComparer.Ordinal).ThenBy(m => m.Language, StringComparer.Ordinal));
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }
}
