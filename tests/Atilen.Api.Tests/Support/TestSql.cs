using Microsoft.Data.SqlClient;

namespace Atilen.Api.Tests.Support;

// El SQL Server de las pruebas: en local, el del equipo con la seguridad de Windows (TT_RUN_LOCAL_SQL_TESTS=1); en la
// CI, el contenedor del flujo, con su cadena sin base (TT_TEST_SQL). Cada prueba crea sus bases y las borra al acabar.
internal static class TestSql
{
    private const string LocalServer = "Server=localhost;Integrated Security=True;TrustServerCertificate=True";

    private static string? Configured => Environment.GetEnvironmentVariable("TT_TEST_SQL") is { Length: > 0 } value ? value : null;

    public static bool Available => Configured is not null || Environment.GetEnvironmentVariable("TT_RUN_LOCAL_SQL_TESTS") == "1";

    public static string For(string database) =>
        new SqlConnectionStringBuilder(Configured ?? LocalServer) { InitialCatalog = database, ConnectTimeout = 15 }.ConnectionString;

    public static async Task DropAsync(string database)
    {
        SqlConnection.ClearAllPools();
        await using var connection = new SqlConnection(For("master"));
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            IF DB_ID(@database) IS NOT NULL
            BEGIN
                DECLARE @sql nvarchar(max) = N'ALTER DATABASE ' + QUOTENAME(@database) + N' SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE ' + QUOTENAME(@database) + N';';
                EXEC (@sql);
            END
            """;
        command.Parameters.AddWithValue("@database", database);
        await command.ExecuteNonQueryAsync();
    }
}
