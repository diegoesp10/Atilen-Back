using Atilen.Api.Tests.Support;
using Microsoft.Data.SqlClient;

namespace Atilen.Api.Tests.Isolation;

// Filas y suma de comprobación de cada tabla: si una petición que debía rechazarse escribe algo, cambia la de su tabla.
internal static class DatabaseFingerprint
{
    public static async Task<Dictionary<string, (long Rows, int Checksum)>> TakeAsync(string database)
    {
        await using var connection = new SqlConnection(TestSql.For(database));
        await connection.OpenAsync();
        var tables = new List<string>();
        await using (var list = connection.CreateCommand())
        {
            list.CommandText = "SELECT QUOTENAME(s.name) + '.' + QUOTENAME(t.name) FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id ORDER BY 1";
            await using var reader = await list.ExecuteReaderAsync();
            while (await reader.ReadAsync()) tables.Add(reader.GetString(0));
        }

        var result = new Dictionary<string, (long, int)>();
        foreach (var table in tables)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = $"SELECT COUNT_BIG(*), ISNULL(CHECKSUM_AGG(BINARY_CHECKSUM(*)), 0) FROM {table}";
            await using var reader = await command.ExecuteReaderAsync();
            await reader.ReadAsync();
            result[table] = (reader.GetInt64(0), reader.GetInt32(1));
        }
        return result;
    }

    public static IEnumerable<string> Changes(Dictionary<string, (long Rows, int Checksum)> before, Dictionary<string, (long Rows, int Checksum)> after) =>
        after.Where(t => !before.TryGetValue(t.Key, out var old) || old != t.Value)
            .Select(t => before.TryGetValue(t.Key, out var old)
                ? $"{t.Key}: {old.Rows} → {t.Value.Rows} filas{(old.Rows == t.Value.Rows ? " (alguna cambiada)" : "")}"
                : $"{t.Key}: tabla nueva");
}
