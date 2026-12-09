using System.Data;

namespace Atilen.Infrastructure.RealData;

internal static class RealDataCopySql
{
    public static string DeleteSql(TablePlan plan)
    {
        var sql = $"DELETE t FROM dbo.[{plan.Table}] AS t WHERE NOT EXISTS (SELECT 1 FROM {plan.Temp} AS s WHERE {On(plan.Key)})";
        if (plan.Rule.LocalRows is { } local) sql += $" AND NOT ({local})";
        foreach (var reference in plan.LocalReferences)
            sql += $" AND NOT EXISTS (SELECT 1 FROM dbo.[{reference.Table}] AS r WHERE {string.Join(" AND ", reference.Columns.Select(c => $"r.[{c.Child}] = t.[{c.Parent}]"))})";
        return sql + ";";
    }

    public static string? UpdateSql(TablePlan plan)
    {
        var columns = plan.Columns.Except(plan.Key, StringComparer.OrdinalIgnoreCase)
            .Except(plan.Rule.LocalColumns, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (columns.Count == 0) return null;

        string Source(string column) => plan.Rule.Expressions.GetValueOrDefault(column) ?? $"s.[{column}]";
        var sql = $"UPDATE t SET {string.Join(", ", columns.Select(c => $"t.[{c}] = {Source(c)}"))} " +
            $"FROM dbo.[{plan.Table}] AS t JOIN {plan.Temp} AS s ON {On(plan.Key)} " +
            $"WHERE EXISTS (SELECT {string.Join(", ", columns.Select(Source))} EXCEPT SELECT {string.Join(", ", columns.Select(c => $"t.[{c}]"))})";
        if (plan.Rule.LocalRows is { } local) sql += $" AND NOT ({local})";
        return sql + ";";
    }

    // Una fila nueva que chocaría con otra del entorno en un índice único (p. ej. una ficha del club con la misma
    // referencia) se deja fuera: la copia no se para por ella.
    public static string InsertSql(TablePlan plan)
    {
        var sql = $"INSERT INTO dbo.[{plan.Table}] ({List(plan.Columns)}) SELECT {string.Join(", ", plan.Columns.Select(c => $"s.[{c}]"))} " +
            $"FROM {plan.Temp} AS s WHERE NOT EXISTS (SELECT 1 FROM dbo.[{plan.Table}] AS t WHERE {On(plan.Key)})";
        foreach (var unique in plan.Uniques)
            sql += $" AND NOT EXISTS (SELECT 1 FROM dbo.[{plan.Table}] AS u WHERE {string.Join(" AND ", unique.Select(c => $"u.[{c}] = s.[{c}]"))})";
        return sql + ";";
    }

    private static string On(IReadOnlyList<string> key) => string.Join(" AND ", key.Select(k => $"s.[{k}] = t.[{k}]"));

    public static string List(IEnumerable<string> columns) => string.Join(", ", columns.Select(c => $"[{c}]"));
}

// LocalColumns: columnas del entorno que la copia no toca; LocalRows: filas del entorno que no toca; Expressions: el
// valor que se copia cuando depende de lo que hay en el entorno (t) además de la base real (s).
internal sealed class TableRule(string[] LocalColumns, string? LocalRows = null, Dictionary<string, string>? Expressions = null)
{
    public static readonly TableRule None = new([]);

    public string[] LocalColumns { get; } = LocalColumns;
    public string? LocalRows { get; } = LocalRows;
    public Dictionary<string, string> Expressions { get; } = Expressions ?? [];
}

internal sealed record LocalReference(string Table, IReadOnlyList<(string Child, string Parent)> Columns);

internal sealed record TablePlan(
    string Table,
    string Temp,
    IReadOnlyList<string> Columns,
    IReadOnlyList<string> Key,
    IReadOnlyList<List<string>> Uniques,
    IReadOnlyList<LocalReference> LocalReferences,
    TableRule Rule);
