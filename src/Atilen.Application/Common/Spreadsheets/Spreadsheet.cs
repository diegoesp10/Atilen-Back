using System.Diagnostics.CodeAnalysis;

namespace Atilen.Application.Common.Spreadsheets;

// Lo que se exporta para una hoja de cálculo, sin atarse al formato: cada hoja lleva un título, una línea debajo y una o
// varias tablas, una debajo de otra. XlsxWriter y CsvWriter lo escriben.

public enum CellKind
{
    Text,
    [SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "Es el nombre del formato de celda (número entero).")]
    Integer,
    // En euros (decimal), con dos decimales.
    Money,
    // Fecha y hora de España, ya pasada a la hora local (DateTime sin zona).
    DateTime,
}

public sealed record SheetColumn(string Header, CellKind Kind = CellKind.Text, double Width = 14);

// Una celda con su tipo propio, cuando no es el de su columna (en una tabla «Concepto / Valor», por ejemplo).
public sealed record SheetCell(object? Value, CellKind Kind);

// En la fila de totales: la suma de la columna. En Excel va como fórmula (SUBTOTAL, que sigue al filtro).
public sealed record SheetSum
{
    public static readonly SheetSum Instance = new();

    private SheetSum() { }
}

// Una tabla: cabecera, filas y, si viene, una fila de totales al final. Las filas son valores (string, int, long, decimal,
// DateTime, SheetCell o null para una celda vacía) en el orden de las columnas.
public sealed record SheetTable(
    IReadOnlyList<SheetColumn> Columns,
    IReadOnlyList<IReadOnlyList<object?>> Rows,
    IReadOnlyList<object?>? Totals = null,
    string? Caption = null,
    bool Filter = true);

public sealed record Sheet(string Name, IReadOnlyList<SheetTable> Tables, string? Title = null, string? Subtitle = null);

public static class SheetValues
{
    // Lo que vale una celda numérica para sumarla; null si no es un número.
    public static decimal? Number(object? value) => value switch
    {
        SheetCell cell => Number(cell.Value),
        int i => i,
        long l => l,
        decimal d => d,
        double d => (decimal)d,
        _ => null,
    };

    public static decimal SumOf(SheetTable table, int column) =>
        table.Rows.Sum(row => column < row.Count ? Number(row[column]) ?? 0 : 0);
}
