using System.Globalization;
using System.Text;

namespace Atilen.Application.Common.Spreadsheets;

// Una tabla en CSV para un Excel en español: punto y coma, coma decimal y BOM UTF-8. La fila de totales va tras una
// línea en blanco. Nada que Excel lea como fórmula.
public static class CsvWriter
{
    public const string ContentType = "text/csv; charset=utf-8";

    // El salto del RFC 4180, el mismo en cualquier servidor: AppendLine pondría el del sistema (\n en el Linux de Docker).
    private const string NewLine = "\r\n";

    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

    public static byte[] Write(SheetTable table)
    {
        var lines = new List<string>(table.Rows.Count + 3) { Line(table.Columns.Select(c => c.Header)) };
        foreach (var row in table.Rows)
            lines.Add(Line(table.Columns.Select((column, c) => Text(c < row.Count ? row[c] : null, column.Kind))));
        if (table.Totals is { } totals)
        {
            lines.Add(string.Empty);
            lines.Add(Line(table.Columns.Select((column, c) =>
            {
                var value = c < totals.Count ? totals[c] : null;
                return Text(value is SheetSum ? SumAs(SheetValues.SumOf(table, c), column.Kind) : value, column.Kind);
            })));
        }
        var csv = string.Join(NewLine, lines) + NewLine;
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(csv)];
    }

    // Lo que no es dinero, sin decimales.
    private static decimal SumAs(decimal sum, CellKind kind) => kind == CellKind.Money ? sum : (long)sum;

    private static string Text(object? value, CellKind kind)
    {
        if (value is SheetCell cell) (value, kind) = (cell.Value, cell.Kind);
        return value switch
        {
            null => string.Empty,
            DateTime date => date.ToString("dd/MM/yyyy HH:mm", Spanish),
            decimal money when kind == CellKind.Money => money.ToString("0.00", Spanish),
            IFormattable number => number.ToString(null, Spanish),
            _ => value.ToString() ?? string.Empty,
        };
    }

    private static string Line(IEnumerable<string> cells) => string.Join(';', cells.Select(Cell));

    // Comillas si hace falta, y nada que Excel lea como fórmula.
    private static string Cell(string value)
    {
        if (value.Length > 0 && "=+-@".Contains(value[0]) && !decimal.TryParse(value, NumberStyles.Number, Spanish, out _))
            value = "'" + value;
        return value.IndexOfAny([';', '"', '\n', '\r']) >= 0 ? $"\"{value.Replace("\"", "\"\"")}\"" : value;
    }
}
