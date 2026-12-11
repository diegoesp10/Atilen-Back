using System.Diagnostics;
using Microsoft.Data.SqlClient;

namespace Atilen.Testing;

// El SQL Server de las pruebas: en local, el del equipo con la seguridad de Windows (TT_RUN_LOCAL_SQL_TESTS=1); en la
// CI, el contenedor del flujo, con su cadena sin base (TT_TEST_SQL).
//
// Toda base de una prueba se llama «Atilen_Test_<proceso>_<para qué>_<id>» y se borra al acabar. Si la ejecución se
// corta antes (se cierra a medias, se para la depuración), la base se queda; por eso la primera prueba de cada ejecución
// borra las que llevan ese prefijo y el número de un proceso que ya no existe. Las de otra ejecución que siga en marcha,
// como la del otro proyecto de pruebas, no se tocan.
public static class TestSql
{
    public const string Prefix = "Atilen_Test_";

    private const string LocalServer = "Server=localhost;Integrated Security=True;TrustServerCertificate=True";

    private static readonly Lazy<Task> Sweep = new(DropOrphansAsync);

    private static string? Configured => Environment.GetEnvironmentVariable("TT_TEST_SQL") is { Length: > 0 } value ? value : null;

    // Las pruebas de [LocalSqlFact]: solo en el equipo, con su SQL Server.
    public static bool LocalEnabled => Environment.GetEnvironmentVariable("TT_RUN_LOCAL_SQL_TESTS") == "1";

    public static bool Available => Configured is not null || LocalEnabled;

    public static string For(string database) =>
        new SqlConnectionStringBuilder(Configured ?? LocalServer) { InitialCatalog = database, ConnectTimeout = 15 }.ConnectionString;

    // Un nombre libre; la base no existe hasta que alguien la crea.
    public static string NewName(string purpose) => $"{Prefix}{Environment.ProcessId}_{purpose}_{Guid.NewGuid().ToString("N")[..12]}";

    // Una vez por ejecución, antes de la primera base.
    public static Task SweepOrphansAsync() => Sweep.Value;

    public static async Task DropAsync(string database)
    {
        using (var pooled = new SqlConnection(For(database))) SqlConnection.ClearPool(pooled);
        await using var connection = new SqlConnection(For("master"));
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        // Una base sin conexión se pone en línea antes: si no, DROP DATABASE deja sus ficheros en el disco. Una a medio
        // restaurar no admite ALTER DATABASE, pero sí DROP.
        command.CommandText = """
            DECLARE @state nvarchar(60) = (SELECT state_desc FROM sys.databases WHERE name = @database);
            IF @state IS NOT NULL
            BEGIN
                DECLARE @name nvarchar(300) = QUOTENAME(@database);
                IF @state = N'OFFLINE' EXEC (N'ALTER DATABASE ' + @name + N' SET ONLINE;');
                IF @state IN (N'ONLINE', N'OFFLINE') EXEC (N'ALTER DATABASE ' + @name + N' SET SINGLE_USER WITH ROLLBACK IMMEDIATE;');
                EXEC (N'DROP DATABASE ' + @name + N';');
            END
            """;
        command.Parameters.AddWithValue("@database", database);
        await command.ExecuteNonQueryAsync();
    }

    // Las bases de las pruebas que hay en el servidor: de esta ejecución, de otra en marcha o huérfanas.
    public static async Task<IReadOnlyList<string>> ListAsync()
    {
        var names = new List<string>();
        await using var connection = new SqlConnection(For("master"));
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sys.databases WHERE name LIKE @prefix ESCAPE N'\\'";
        command.Parameters.AddWithValue("@prefix", Prefix.Replace("_", "\\_", StringComparison.Ordinal) + "%");
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) names.Add(reader.GetString(0));
        return names;
    }

    // Borra las huérfanas cada vez que se llama; SweepOrphansAsync, solo la primera.
    public static async Task DropOrphansAsync()
    {
        foreach (var name in (await ListAsync()).Where(IsOrphan))
        {
            try
            {
                await DropAsync(name);
            }
            catch (SqlException)
            {
                // Otra ejecución la está borrando a la vez; la siguiente lo vuelve a intentar.
            }
        }
    }

    // Sin el número de un proceso en el nombre, no es de estas pruebas: no se toca. Con él, es huérfana si ese proceso ya
    // no existe (GetProcessById solo devuelve los que están en marcha).
    private static bool IsOrphan(string database)
    {
        var owner = database[Prefix.Length..].Split('_')[0];
        if (!int.TryParse(owner, out var processId)) return false;
        try
        {
            using var running = Process.GetProcessById(processId);
            return false;
        }
        catch (ArgumentException)
        {
            return true;
        }
    }
}
