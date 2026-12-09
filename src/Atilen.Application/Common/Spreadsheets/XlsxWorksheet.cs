using System.Globalization;
using System.Text;
using System.Xml;
using static Atilen.Application.Common.Spreadsheets.XlsxWriter;

namespace Atilen.Application.Common.Spreadsheets;

// Cada hoja (xl/worksheets/sheetN.xml): título y subtítulo, las tablas con su cabecera, sus filas y sus totales, el
// filtro y cómo se imprime.
internal static class XlsxWorksheet
{
    public static void Worksheet(XmlWriter w, Sheet sheet)
    {
        var columns = sheet.Tables.Count == 0 ? 0 : sheet.Tables.Max(t => t.Columns.Count);
        var single = sheet.Tables is [var only] && only.Caption is null ? only : null;
        var firstRow = (sheet.Title is null ? 0 : 1) + (sheet.Subtitle is null ? 0 : 1);
        if (firstRow > 0) firstRow++;
        var headerRow = firstRow + 1;

        w.WriteStartElement("worksheet", MainNs);
        w.WriteAttributeString("xmlns", "r", null, RelNs);

        // Al imprimir, todas las columnas en el ancho de la página.
        w.WriteStartElement("sheetPr", MainNs);
        w.WriteStartElement("pageSetUpPr", MainNs);
        w.WriteAttributeString("fitToPage", "1");
        w.WriteEndElement();
        w.WriteEndElement();

        // La cabecera de una tabla sola queda fija al bajar.
        w.WriteStartElement("sheetViews", MainNs);
        w.WriteStartElement("sheetView", MainNs);
        w.WriteAttributeString("workbookViewId", "0");
        if (single is not null && single.Rows.Count > 0)
        {
            w.WriteStartElement("pane", MainNs);
            w.WriteAttributeString("ySplit", headerRow.ToString(CultureInfo.InvariantCulture));
            w.WriteAttributeString("topLeftCell", $"A{headerRow + 1}");
            w.WriteAttributeString("activePane", "bottomLeft");
            w.WriteAttributeString("state", "frozen");
            w.WriteEndElement();
        }
        w.WriteEndElement();
        w.WriteEndElement();

        if (columns > 0)
        {
            w.WriteStartElement("cols", MainNs);
            for (var c = 0; c < columns; c++)
            {
                var width = sheet.Tables.Where(t => c < t.Columns.Count).Max(t => t.Columns[c].Width);
                w.WriteStartElement("col", MainNs);
                w.WriteAttributeString("min", (c + 1).ToString(CultureInfo.InvariantCulture));
                w.WriteAttributeString("max", (c + 1).ToString(CultureInfo.InvariantCulture));
                w.WriteAttributeString("width", width.ToString("0.##", CultureInfo.InvariantCulture));
                w.WriteAttributeString("customWidth", "1");
                w.WriteEndElement();
            }
            w.WriteEndElement();
        }

        w.WriteStartElement("sheetData", MainNs);
        var row = 0;
        if (sheet.Title is not null) Row(w, ++row, [(sheet.Title, Style.Title)]);
        if (sheet.Subtitle is not null) Row(w, ++row, [(sheet.Subtitle, Style.Subtitle)]);
        if (row > 0) row++;

        string? filter = null;
        for (var t = 0; t < sheet.Tables.Count; t++)
        {
            var table = sheet.Tables[t];
            if (t > 0) row++;
            if (table.Caption is not null) Row(w, ++row, [(table.Caption, Style.Caption)]);

            var header = ++row;
            Row(w, header, table.Columns.Select(col => ((object?)col.Header, col.Kind == CellKind.Text ? Style.Header : Style.HeaderNumber)).ToList());
            var first = row + 1;
            foreach (var values in table.Rows)
                Row(w, ++row, table.Columns.Select((col, c) => Cell(c < values.Count ? values[c] : null, col.Kind, total: false)).ToList());
            var last = row;
            if (table.Totals is { } totals)
                Row(w, ++row, table.Columns.Select((col, c) =>
                {
                    var value = c < totals.Count ? totals[c] : null;
                    return value is SheetSum && table.Rows.Count > 0
                        ? ((object?)new Formula($"SUBTOTAL(109,{Ref(c, first)}:{Ref(c, last)})", SheetValues.SumOf(table, c)), TotalStyle(col.Kind))
                        : Cell(value is SheetSum ? 0 : value, col.Kind, total: true);
                }).ToList());

            if (table == single && table.Filter && table.Rows.Count > 0)
                filter = $"{Ref(0, header)}:{Ref(table.Columns.Count - 1, last)}";
        }
        w.WriteEndElement();

        if (filter is not null)
        {
            w.WriteStartElement("autoFilter", MainNs);
            w.WriteAttributeString("ref", filter);
            w.WriteEndElement();
        }

        // En horizontal y a lo ancho de una página, por si se imprime.
        w.WriteStartElement("pageMargins", MainNs);
        foreach (var (name, value) in new[] { ("left", "0.5"), ("right", "0.5"), ("top", "0.6"), ("bottom", "0.6"), ("header", "0.3"), ("footer", "0.3") })
            w.WriteAttributeString(name, value);
        w.WriteEndElement();
        w.WriteStartElement("pageSetup", MainNs);
        w.WriteAttributeString("orientation", "landscape");
        w.WriteAttributeString("fitToHeight", "0");
        w.WriteEndElement();

        w.WriteEndElement();
    }

    private sealed record Formula(string Text, decimal Cached);

    private static (object? Value, int Style) Cell(object? value, CellKind kind, bool total)
    {
        if (value is SheetCell cell) (value, kind) = (cell.Value, cell.Kind);
        return (value, total ? TotalStyle(kind) : kind switch
        {
            CellKind.Integer => Style.Integer,
            CellKind.Money => Style.Money,
            CellKind.DateTime => Style.DateTime,
            _ => Style.Text,
        });
    }

    private static int TotalStyle(CellKind kind) => kind switch
    {
        CellKind.Integer => Style.TotalInteger,
        CellKind.Money => Style.TotalMoney,
        _ => Style.TotalText,
    };

    private static void Row(XmlWriter w, int index, IReadOnlyList<(object? Value, int Style)> cells)
    {
        w.WriteStartElement("row", MainNs);
        w.WriteAttributeString("r", index.ToString(CultureInfo.InvariantCulture));
        for (var c = 0; c < cells.Count; c++)
        {
            var (value, style) = cells[c];
            if (value is null && style is Style.Text or Style.Integer or Style.Money or Style.DateTime) continue;

            w.WriteStartElement("c", MainNs);
            w.WriteAttributeString("r", Ref(c, index));
            if (style != Style.Text) w.WriteAttributeString("s", style.ToString(CultureInfo.InvariantCulture));
            switch (value)
            {
                case null:
                    break;
                case Formula formula:
                    w.WriteElementString("f", MainNs, formula.Text);
                    w.WriteElementString("v", MainNs, formula.Cached.ToString(CultureInfo.InvariantCulture));
                    break;
                case DateTime date:
                    w.WriteElementString("v", MainNs, (date - new DateTime(1899, 12, 30)).TotalDays.ToString("0.########", CultureInfo.InvariantCulture));
                    break;
                case int or long or decimal or double:
                    w.WriteElementString("v", MainNs, SheetValues.Number(value)!.Value.ToString(CultureInfo.InvariantCulture));
                    break;
                default:
                    w.WriteAttributeString("t", "inlineStr");
                    w.WriteStartElement("is", MainNs);
                    w.WriteStartElement("t", MainNs);
                    var text = XmlSafe(Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty);
                    if (text.Length > 0 && (char.IsWhiteSpace(text[0]) || char.IsWhiteSpace(text[^1])))
                        w.WriteAttributeString("xml", "space", null, "preserve");
                    w.WriteString(text);
                    w.WriteEndElement();
                    w.WriteEndElement();
                    break;
            }
            w.WriteEndElement();
        }
        w.WriteEndElement();
    }

    // Lo que no cabe en XML (caracteres de control pegados en unas notas, medio emoji) se quita en vez de romper el archivo;
    // los emojis enteros (pares sustitutos) se quedan.
    private static string XmlSafe(string text)
    {
        StringBuilder? clean = null;
        for (var i = 0; i < text.Length; i++)
        {
            var pair = i + 1 < text.Length && XmlConvert.IsXmlSurrogatePair(text[i + 1], text[i]);
            var keep = pair || XmlConvert.IsXmlChar(text[i]);
            if (!keep) clean ??= new StringBuilder(text, 0, i, text.Length);
            else if (clean is not null) clean.Append(pair ? text.AsSpan(i, 2) : text.AsSpan(i, 1));
            if (pair) i++;
        }
        return clean?.ToString() ?? text;
    }
}
