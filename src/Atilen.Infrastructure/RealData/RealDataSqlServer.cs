using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Atilen.Infrastructure.RealData;

internal static class RealDataSqlServer
{
    public static async Task<List<string>> ColumnsAsync(SqlConnection connection, SqlTransaction? transaction, string table, CancellationToken cancellationToken) =>
        await ListAsync(connection, transaction,
            "SELECT c.name FROM sys.columns c JOIN sys.types ty ON ty.user_type_id = c.user_type_id " +
            "WHERE c.object_id = OBJECT_ID(@table) AND c.is_computed = 0 AND ty.name NOT IN ('timestamp', 'rowversion') ORDER BY c.column_id;",
            table, r => r.GetString(0), cancellationToken);

    public static async Task<List<string>> PrimaryKeyAsync(SqlConnection connection, SqlTransaction transaction, string table, CancellationToken cancellationToken) =>
        await ListAsync(connection, transaction,
            "SELECT c.name FROM sys.indexes i JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id " +
            "JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id " +
            "WHERE i.object_id = OBJECT_ID(@table) AND i.is_primary_key = 1 ORDER BY ic.key_ordinal;",
            table, r => r.GetString(0), cancellationToken);

    public static async Task<List<List<string>>> UniqueIndexesAsync(SqlConnection connection, SqlTransaction transaction, string table, CancellationToken cancellationToken)
    {
        var rows = await ListAsync(connection, transaction,
            "SELECT i.index_id, c.name FROM sys.indexes i JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id " +
            "JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id " +
            "WHERE i.object_id = OBJECT_ID(@table) AND i.is_unique = 1 AND i.is_primary_key = 0 AND ic.is_included_column = 0 ORDER BY i.index_id, ic.key_ordinal;",
            table, r => (Index: r.GetInt32(0), Column: r.GetString(1)), cancellationToken);
        return rows.GroupBy(r => r.Index).Select(g => g.Select(r => r.Column).ToList()).ToList();
    }

    // Claves ajenas que apuntan a la tabla desde tablas del entorno (las que no se copian).
    public static async Task<List<LocalReference>> LocalReferencesAsync(
        SqlConnection connection, SqlTransaction transaction, string table, IReadOnlyCollection<string> copied, CancellationToken cancellationToken)
    {
        var rows = await ListAsync(connection, transaction,
            "SELECT fk.object_id, OBJECT_NAME(fk.parent_object_id), pc.name, rc.name FROM sys.foreign_keys fk " +
            "JOIN sys.foreign_key_columns fkc ON fkc.constraint_object_id = fk.object_id " +
            "JOIN sys.columns pc ON pc.object_id = fkc.parent_object_id AND pc.column_id = fkc.parent_column_id " +
            "JOIN sys.columns rc ON rc.object_id = fkc.referenced_object_id AND rc.column_id = fkc.referenced_column_id " +
            "WHERE fk.referenced_object_id = OBJECT_ID(@table);",
            table, r => (Id: r.GetInt32(0), Child: r.GetString(1), ChildColumn: r.GetString(2), ParentColumn: r.GetString(3)), cancellationToken);
        return rows
            .Where(r => !copied.Contains(r.Child, StringComparer.OrdinalIgnoreCase))
            .GroupBy(r => (r.Id, r.Child))
            .Select(g => new LocalReference(g.Key.Child, g.Select(r => (r.ChildColumn, r.ParentColumn)).ToList()))
            .ToList();
    }

    public static async Task<bool> HasIdentityAsync(SqlConnection connection, SqlTransaction transaction, string table, CancellationToken cancellationToken)
    {
        await using var command = new SqlCommand("SELECT COUNT(*) FROM sys.identity_columns WHERE object_id = OBJECT_ID(@table);", connection, transaction);
        command.Parameters.AddWithValue("@table", $"dbo.{table}");
        return (int)(await command.ExecuteScalarAsync(cancellationToken))! > 0;
    }

    public static async Task<List<(Guid TeamId, string Key)>> TeamCrestsAsync(SqlConnection connection, SqlTransaction transaction, CancellationToken cancellationToken)
    {
        var crests = new List<(Guid, string)>();
        await using var reader = await ReadAsync(connection, transaction, "SELECT Id, CrestKey FROM dbo.Teams WHERE CrestKey IS NOT NULL;", cancellationToken);
        while (await reader.ReadAsync(cancellationToken)) crests.Add((reader.GetGuid(0), reader.GetString(1)));
        return crests;
    }

    private static async Task<List<T>> ListAsync<T>(
        SqlConnection connection, SqlTransaction? transaction, string sql, string table, Func<SqlDataReader, T> map, CancellationToken cancellationToken)
    {
        await using var command = new SqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue("@table", $"dbo.{table}");
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var items = new List<T>();
        while (await reader.ReadAsync(cancellationToken)) items.Add(map(reader));
        return items;
    }

    public static async Task<SqlDataReader> ReadAsync(SqlConnection connection, SqlTransaction? transaction, string sql, CancellationToken cancellationToken)
    {
        var command = new SqlCommand(sql, connection, transaction) { CommandTimeout = 300 };
        return await command.ExecuteReaderAsync(cancellationToken);
    }

    public static async Task ExecuteAsync(SqlConnection connection, SqlTransaction transaction, string sql, CancellationToken cancellationToken)
    {
        await using var command = new SqlCommand(sql, connection, transaction) { CommandTimeout = 300 };
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public static async Task<int> CountAsync(SqlConnection connection, SqlTransaction transaction, string? sql, CancellationToken cancellationToken)
    {
        if (sql is null) return 0;
        await using var command = new SqlCommand(sql, connection, transaction) { CommandTimeout = 300 };
        return await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public static async Task<T> ScalarAsync<T>(SqlConnection connection, SqlTransaction? transaction, string sql, CancellationToken cancellationToken)
    {
        await using var command = new SqlCommand(sql, connection, transaction);
        return (T)(await command.ExecuteScalarAsync(cancellationToken))!;
    }
}
