using System.Globalization;
using System.Text;
using Microsoft.Data.SqlClient;

namespace Atilen.Infrastructure.Backups;

// Lo que las copias le piden a SQL Server: la copia de una base a un .bak, restaurarla, comprobarla y borrar la de prueba.
// SQL Server escribe y lee los .bak en su propio disco (Backup:SqlDirectory). Los nombres de bases y archivos van siempre
// como parámetros o con QUOTENAME, nunca pegados al texto.
internal static class SqlServerBackups
{
    // Copiar, restaurar o comprobar una base grande puede tardar: sin límite de tiempo (lo corta el trabajo si se cancela).
    private const int NoTimeout = 0;

    public static string DatabaseOf(string connectionString) => new SqlConnectionStringBuilder(connectionString).InitialCatalog;

    public static string ServerOf(string connectionString) => new SqlConnectionStringBuilder(connectionString).DataSource;

    // Completa, con suma de comprobación de cada página. COPY_ONLY: si quien administra el servidor hace sus propias copias,
    // estas no se meten en su cadena.
    public static async Task BackupAsync(string connectionString, string database, string sqlPath, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(connectionString, null, cancellationToken);
        await ExecuteAsync(connection,
            "BACKUP DATABASE @database TO DISK = @path WITH COPY_ONLY, INIT, FORMAT, CHECKSUM;",
            cancellationToken, ("@database", database), ("@path", sqlPath));
    }

    public static async Task<ServerInfo> ServerInfoAsync(string connectionString, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(connectionString, null, cancellationToken);
        await using var command = Command(connection,
            "SELECT CAST(SERVERPROPERTY('ProductVersion') AS nvarchar(128)), CAST(SERVERPROPERTY('Edition') AS nvarchar(128));");
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        return new ServerInfo(reader.GetString(0), reader.GetString(1));
    }

    // Filas de cada tabla (las que dice el propio SQL Server, sin recorrerlas) y la última migración aplicada.
    public static async Task<DatabaseContents> ContentsAsync(string connectionString, string database, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(connectionString, database, cancellationToken);
        var tables = new SortedDictionary<string, long>(StringComparer.Ordinal);
        await using (var command = Command(connection, """
            SELECT s.name + N'.' + t.name, SUM(p.rows)
            FROM sys.tables t
            JOIN sys.schemas s ON s.schema_id = t.schema_id
            JOIN sys.partitions p ON p.object_id = t.object_id AND p.index_id IN (0, 1)
            WHERE t.is_ms_shipped = 0
            GROUP BY s.name, t.name;
            """))
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
                tables[reader.GetString(0)] = reader.GetInt64(1);
        }

        string? migration = null;
        if (tables.ContainsKey("dbo.__EFMigrationsHistory"))
        {
            await using var command = Command(connection, "SELECT TOP (1) MigrationId FROM dbo.__EFMigrationsHistory ORDER BY MigrationId DESC;");
            migration = await command.ExecuteScalarAsync(cancellationToken) as string;
        }
        return new DatabaseContents(tables, migration);
    }

    public static async Task<bool> ExistsAsync(string connectionString, string database, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(connectionString, "master", cancellationToken);
        await using var command = Command(connection, "SELECT DB_ID(@database);", ("@database", database));
        return await command.ExecuteScalarAsync(cancellationToken) is not (null or DBNull);
    }

    // Restaura el .bak como la base «database», con sus archivos en las carpetas de datos y registro del servidor.
    // replace: sustituye la base si ya existe (la restauración de verdad, con la app parada); si no, falla si existe.
    public static async Task RestoreAsync(string connectionString, string sqlPath, string database, bool replace, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(connectionString, "master", cancellationToken);

        var files = new List<(string Logical, string Type, string Physical)>();
        await using (var list = Command(connection, "RESTORE FILELISTONLY FROM DISK = @path;", ("@path", sqlPath)))
        await using (var reader = await list.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
                files.Add((reader.GetString(reader.GetOrdinal("LogicalName")), reader.GetString(reader.GetOrdinal("Type")), reader.GetString(reader.GetOrdinal("PhysicalName"))));
        }

        string dataPath, logPath;
        await using (var paths = Command(connection,
            "SELECT CAST(SERVERPROPERTY('InstanceDefaultDataPath') AS nvarchar(4000)), CAST(SERVERPROPERTY('InstanceDefaultLogPath') AS nvarchar(4000));"))
        await using (var reader = await paths.ExecuteReaderAsync(cancellationToken))
        {
            await reader.ReadAsync(cancellationToken);
            (dataPath, logPath) = (reader.GetString(0), reader.GetString(1));
        }

        // Al sustituir una base, sus archivos se quedan donde estaban (si la copia tiene los mismos de cada tipo): así no
        // quedan sueltos los de antes. Se pone fuera de línea para echar a quien la esté usando.
        var existing = replace ? await FilesOfAsync(connection, database, cancellationToken) : [];
        if (replace && existing.Count > 0)
        {
            await ExecuteAsync(connection,
                "DECLARE @sql nvarchar(max) = N'ALTER DATABASE ' + QUOTENAME(@database) + N' SET OFFLINE WITH ROLLBACK IMMEDIATE;'; EXEC (@sql);",
                cancellationToken, ("@database", database));
        }
        var existingData = existing.Where(f => f.Type != "L").Select(f => f.Physical).ToList();
        var existingLogs = existing.Where(f => f.Type == "L").Select(f => f.Physical).ToList();
        var keepPaths = existing.Count > 0
            && files.Count(f => f.Type == "L") == existingLogs.Count
            && files.Count(f => f.Type != "L") == existingData.Count;

        var sql = new StringBuilder("RESTORE DATABASE @database FROM DISK = @path WITH ");
        var parameters = new List<(string, object)> { ("@database", database), ("@path", sqlPath) };
        int nextData = 0, nextLog = 0;
        for (var i = 0; i < files.Count; i++)
        {
            var (logical, type, physical) = files[i];
            var log = type == "L";
            var target = keepPaths
                ? log ? existingLogs[nextLog++] : existingData[nextData++]
                : $"{(log ? logPath : dataPath)}{database}_{i}{Path.GetExtension(physical.Replace('\\', '/'))}";
            sql.Append(CultureInfo.InvariantCulture, $"MOVE @logical{i} TO @physical{i}, ");
            parameters.Add(($"@logical{i}", logical));
            parameters.Add(($"@physical{i}", target));
        }
        sql.Append(replace ? "REPLACE, " : "").Append("CHECKSUM, RECOVERY;");
        await ExecuteAsync(connection, sql.ToString(), cancellationToken, [.. parameters]);
    }

    // Los archivos de una base que ya existe, en orden: «L» los del registro, «D» los de datos (vale aunque esté fuera de línea).
    private static async Task<List<(string Type, string Physical)>> FilesOfAsync(SqlConnection connection, string database, CancellationToken cancellationToken)
    {
        var files = new List<(string Type, string Physical)>();
        await using var command = Command(connection,
            "SELECT CASE type WHEN 1 THEN N'L' ELSE N'D' END, physical_name FROM sys.master_files WHERE database_id = DB_ID(@database) ORDER BY file_id;",
            ("@database", database));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            files.Add((reader.GetString(0), reader.GetString(1)));
        return files;
    }

    // DBCC CHECKDB: cualquier página dañada sale como error y la prueba falla.
    public static async Task CheckAsync(string connectionString, string database, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(connectionString, "master", cancellationToken);
        await ExecuteAsync(connection,
            "DECLARE @sql nvarchar(max) = N'DBCC CHECKDB (' + QUOTENAME(@database) + N') WITH NO_INFOMSGS, ALL_ERRORMSGS;'; EXEC (@sql);",
            cancellationToken, ("@database", database));
    }

    public static async Task DropAsync(string connectionString, string database, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(connectionString, "master", cancellationToken);
        await ExecuteAsync(connection, """
            IF DB_ID(@database) IS NOT NULL
            BEGIN
                DECLARE @name nvarchar(300) = QUOTENAME(@database);
                EXEC (N'ALTER DATABASE ' + @name + N' SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE ' + @name + N';');
            END
            """, cancellationToken, ("@database", database));
    }

    private static async Task<SqlConnection> OpenAsync(string connectionString, string? database, CancellationToken cancellationToken)
    {
        var builder = new SqlConnectionStringBuilder(connectionString);
        if (database is not null) builder.InitialCatalog = database;
        // Cada operación con su propia conexión, sin pool: DROP DATABASE no espera a conexiones que se quedaron abiertas en él.
        builder.Pooling = false;
        var connection = new SqlConnection(builder.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }

    private static SqlCommand Command(SqlConnection connection, string sql, params (string Name, object Value)[] parameters)
    {
        var command = new SqlCommand(sql, connection) { CommandTimeout = NoTimeout };
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        return command;
    }

    private static async Task ExecuteAsync(SqlConnection connection, string sql, CancellationToken cancellationToken, params (string Name, object Value)[] parameters)
    {
        await using var command = Command(connection, sql, parameters);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}

internal sealed record ServerInfo(string Version, string Edition);

internal sealed record DatabaseContents(IReadOnlyDictionary<string, long> Tables, string? LastMigration);
