using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Atilen.Application.Tests;

// Las bases de las pruebas no se quedan en el SQL Server del equipo: el 11-12-2026 había ocho de ejecuciones cortadas o
// de migraciones que fallaron a medias.
public class TestDatabaseSqlTests
{
    [LocalSqlFact]
    public async Task The_database_is_dropped_when_it_is_released()
    {
        string name;
        await using (var database = await TestDatabase.CreateAsync("Released"))
        {
            name = database.Name;
            await using var db = database.Context();
            Assert.True(await db.Database.CanConnectAsync());
            Assert.Contains(name, await TestSql.ListAsync());
        }

        Assert.DoesNotContain(name, await TestSql.ListAsync());
    }

    [LocalSqlFact]
    public async Task A_database_whose_migrations_fail_is_dropped_before_the_error_reaches_the_test()
    {
        var before = await TestSql.ListAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => TestDatabase.CreateAsync("BrokenMigration", targetMigration: "NoExiste"));

        Assert.DoesNotContain(await TestSql.ListAsync(), name => name.Contains("_BrokenMigration_", StringComparison.Ordinal) && !before.Contains(name));
    }

    [LocalSqlFact]
    public async Task The_sweep_drops_the_databases_of_finished_runs_and_keeps_those_of_running_ones()
    {
        // int.MaxValue no es el número de ningún proceso: es la base de una ejecución que ya acabó.
        var orphan = $"{TestSql.Prefix}{int.MaxValue}_Orphan_{Guid.NewGuid().ToString("N")[..12]}";
        var running = TestSql.NewName("Running");
        try
        {
            await CreateEmptyAsync(orphan);
            await CreateEmptyAsync(running);

            await TestSql.DropOrphansAsync();

            var left = await TestSql.ListAsync();
            Assert.DoesNotContain(orphan, left);
            Assert.Contains(running, left);
        }
        finally
        {
            await TestSql.DropAsync(orphan);
            await TestSql.DropAsync(running);
        }
    }

    private static async Task CreateEmptyAsync(string name)
    {
        await using var connection = new SqlConnection(TestSql.For("master"));
        await connection.OpenAsync();
        await using var command = new SqlCommand($"CREATE DATABASE [{name}];", connection);
        await command.ExecuteNonQueryAsync();
    }
}
