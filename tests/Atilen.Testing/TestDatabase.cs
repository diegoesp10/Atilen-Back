using Atilen.Infrastructure.Persistence;
using Atilen.Infrastructure.RealData;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Atilen.Testing;

// Una base de SQL Server solo para una prueba, con sus migraciones ya aplicadas; nunca la de desarrollo. Se borra al
// liberarla (`await using`), y también si las migraciones fallan a medias: entonces no llega a haber nada que liberar.
public sealed class TestDatabase : IAsyncDisposable
{
    private TestDatabase(string name)
    {
        Name = name;
        ConnectionString = TestSql.For(name);
        Options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(ConnectionString).Options;
    }

    public string Name { get; }

    public string ConnectionString { get; }

    public DbContextOptions<AppDbContext> Options { get; }

    public AppDbContext Context() => new(Options);

    // La base de un entorno. Con targetMigration se queda en esa migración en vez de llegar a la última.
    public static Task<TestDatabase> CreateAsync(string purpose, string? targetMigration = null) =>
        MigratedAsync<AppDbContext>(purpose, options => new(options), targetMigration);

    // La base de datos reales, con sus propias migraciones.
    public static Task<TestDatabase> CreateRealDataAsync(string purpose) =>
        MigratedAsync<RealDataDbContext>(purpose, options => new(options), targetMigration: null);

    public ValueTask DisposeAsync() => new(TestSql.DropAsync(Name));

    private static async Task<TestDatabase> MigratedAsync<TContext>(
        string purpose, Func<DbContextOptions<TContext>, TContext> context, string? targetMigration)
        where TContext : DbContext
    {
        await TestSql.SweepOrphansAsync();
        var database = new TestDatabase(TestSql.NewName(purpose));
        try
        {
            await using var db = context(new DbContextOptionsBuilder<TContext>().UseSqlServer(database.ConnectionString).Options);
            await db.GetService<IMigrator>().MigrateAsync(targetMigration);
        }
        catch
        {
            await database.DisposeAsync();
            throw;
        }
        return database;
    }
}
