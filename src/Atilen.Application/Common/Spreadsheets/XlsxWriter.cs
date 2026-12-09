using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace Atilen.Application.Common.Spreadsheets;

// Libro de Excel (.xlsx, Office Open XML) sin librerías: un zip con el libro, los estilos y una hoja por cada Sheet. Los
// textos van en la propia celda (inlineStr), las cifras como números con su formato (miles, euros, fecha) para que se
// puedan sumar y filtrar. Cada hoja: título y subtítulo arriba, cada tabla con su cabecera en azul oscuro y la fila de
// totales en negrita; con una sola tabla, la cabecera queda fija al bajar y lleva el filtro de Excel.
public static class XlsxWriter
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    // Excel no admite más de 31 caracteres en el nombre de una hoja ni estos signos.
    private const int MaxSheetName = 31;
    private const string InvalidSheetChars = @"[]:*?/\";

    private static class Style
    {
        public const int Text = 0;
        public const int Header = 1;
        public const int HeaderNumber = 2;
        public const int Integer = 3;
        public const int Money = 4;
        public const int DateTime = 5;
        public const int Title = 6;
        public const int Subtitle = 7;
        public const int Caption = 8;
        public const int TotalText = 9;
        public const int TotalInteger = 10;
        public const int TotalMoney = 11;
    }

    public static byte[] Write(IReadOnlyList<Sheet> sheets)
    {
        if (sheets.Count == 0) throw new ArgumentException("Un libro necesita al menos una hoja.", nameof(sheets));
        var names = UniqueNames(sheets);

        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            Entry(zip, "[Content_Types].xml", w => ContentTypes(w, sheets.Count));
            Entry(zip, "_rels/.rels", RootRelations);
            Entry(zip, "xl/workbook.xml", w => Workbook(w, names));
            Entry(zip, "xl/_rels/workbook.xml.rels", w => WorkbookRelations(w, sheets.Count));
            Entry(zip, "xl/styles.xml", Styles);
            for (var i = 0; i < sheets.Count; i++)
            {
                var sheet = sheets[i];
                Entry(zip, $"xl/worksheets/sheet{i + 1}.xml", w => Worksheet(w, sheet));
            }
        }
        return buffer.ToArray();
    }

    private const string MainNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string RelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string PackageRelNs = "http://schemas.openxmlformats.org/package/2006/relationships";

    private static void Entry(ZipArchive zip, string path, Action<XmlWriter> write)
    {
        var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
        using var stream = entry.Open();
        using var writer = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = new UTF8Encoding(false) });
        writer.WriteStartDocument(standalone: true);
        write(writer);
        writer.WriteEndDocument();
    }

    private static void ContentTypes(XmlWriter w, int sheets)
    {
        const string ns = "http://schemas.openxmlformats.org/package/2006/content-types";
        w.WriteStartElement("Types", ns);
        Default("rels", "application/vnd.openxmlformats-package.relationships+xml");
        Default("xml", "application/xml");
        Override("/xl/workbook.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml");
        Override("/xl/styles.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml");
        for (var i = 1; i <= sheets; i++)
            Override($"/xl/worksheets/sheet{i}.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml");
        w.WriteEndElement();

        void Default(string extension, string type)
        {
            w.WriteStartElement("Default", ns);
            w.WriteAttributeString("Extension", extension);
            w.WriteAttributeString("ContentType", type);
            w.WriteEndElement();
        }

        void Override(string part, string type)
        {
            w.WriteStartElement("Override", ns);
            w.WriteAttributeString("PartName", part);
            w.WriteAttributeString("ContentType", type);
            w.WriteEndElement();
        }
    }

    private static void RootRelations(XmlWriter w)
    {
        w.WriteStartElement("Relationships", PackageRelNs);
        Relationship(w, "rId1", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument", "xl/workbook.xml");
        w.WriteEndElement();
    }

    private static void WorkbookRelations(XmlWriter w, int sheets)
    {
        w.WriteStartElement("Relationships", PackageRelNs);
        for (var i = 1; i <= sheets; i++)
            Relationship(w, $"rId{i}", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet", $"worksheets/sheet{i}.xml");
        Relationship(w, $"rId{sheets + 1}", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles", "styles.xml");
        w.WriteEndElement();
    }

    private static void Relationship(XmlWriter w, string id, string type, string target)
    {
        w.WriteStartElement("Relationship", PackageRelNs);
        w.WriteAttributeString("Id", id);
        w.WriteAttributeString("Type", type);
        w.WriteAttributeString("Target", target);
        w.WriteEndElement();
    }

    private static void Workbook(XmlWriter w, IReadOnlyList<string> names)
    {
        w.WriteStartElement("workbook", MainNs);
        w.WriteAttributeString("xmlns", "r", null, RelNs);
        w.WriteStartElement("sheets", MainNs);
        for (var i = 0; i < names.Count; i++)
        {
            w.WriteStartElement("sheet", MainNs);
            w.WriteAttributeString("name", names[i]);
            w.WriteAttributeString("sheetId", (i + 1).ToString(CultureInfo.InvariantCulture));
            w.WriteAttributeString("id", RelNs, $"rId{i + 1}");
            w.WriteEndElement();
        }
        w.WriteEndElement();
        w.WriteEndElement();
    }

    // Formatos propios desde el 164 (los anteriores son de Excel): euros con miles y dos decimales, y fecha con hora.
    private static void Styles(XmlWriter w)
    {
        w.WriteStartElement("styleSheet", MainNs);

        w.WriteStartElement("numFmts", MainNs);
        w.WriteAttributeString("count", "2");
        NumberFormat(164, "#,##0.00\\ \"€\"");
        NumberFormat(165, "dd/mm/yyyy\\ hh:mm");
        w.WriteEndElement();

        // 0 normal, 1 negrita, 2 cabecera (blanca en negrita), 3 título, 4 subtítulo gris.
        w.WriteStartElement("fonts", MainNs);
        w.WriteAttributeString("count", "5");
        Font(bold: false, size: 11, color: null);
        Font(bold: true, size: 11, color: null);
        Font(bold: true, size: 11, color: "FFFFFFFF");
        Font(bold: true, size: 16, color: "FF0F1B33");
        Font(bold: false, size: 10, color: "FF64748B");
        w.WriteEndElement();

        // Los dos primeros rellenos los reserva Excel; 2 es el azul oscuro de la cabecera.
        w.WriteStartElement("fills", MainNs);
        w.WriteAttributeString("count", "3");
        Fill("none", null);
        Fill("gray125", null);
        Fill("solid", "FF1E3A5F");
        w.WriteEndElement();

        // 0 sin borde, 1 línea fina arriba (totales).
        w.WriteStartElement("borders", MainNs);
        w.WriteAttributeString("count", "2");
        Border(top: false);
        Border(top: true);
        w.WriteEndElement();

        w.WriteStartElement("cellStyleXfs", MainNs);
        w.WriteAttributeString("count", "1");
        Xf(numFmt: 0, font: 0, fill: 0, border: 0, alignRight: false, inCellStyle: true);
        w.WriteEndElement();

        // En el orden de Style.
        w.WriteStartElement("cellXfs", MainNs);
        w.WriteAttributeString("count", "12");
        Xf(numFmt: 0, font: 0, fill: 0, border: 0, alignRight: false);
        Xf(numFmt: 0, font: 2, fill: 2, border: 0, alignRight: false);
        Xf(numFmt: 0, font: 2, fill: 2, border: 0, alignRight: true);
        Xf(numFmt: 3, font: 0, fill: 0, border: 0, alignRight: false);
        Xf(numFmt: 164, font: 0, fill: 0, border: 0, alignRight: false);
        Xf(numFmt: 165, font: 0, fill: 0, border: 0, alignRight: false);
        Xf(numFmt: 0, font: 3, fill: 0, border: 0, alignRight: false);
        Xf(numFmt: 0, font: 4, fill: 0, border: 0, alignRight: false);
        Xf(numFmt: 0, font: 1, fill: 0, border: 0, alignRight: false);
        Xf(numFmt: 0, font: 1, fill: 0, border: 1, alignRight: false);
        Xf(numFmt: 3, font: 1, fill: 0, border: 1, alignRight: false);
        Xf(numFmt: 164, font: 1, fill: 0, border: 1, alignRight: false);
        w.WriteEndElement();

        w.WriteStartElement("cellStyles", MainNs);
        w.WriteAttributeString("count", "1");
        w.WriteStartElement("cellStyle", MainNs);
        w.WriteAttributeString("name", "Normal");
        w.WriteAttributeString("xfId", "0");
        w.WriteAttributeString("builtinId", "0");
        w.WriteEndElement();
        w.WriteEndElement();

        w.WriteEndElement();

        void NumberFormat(int id, string code)
        {
            w.WriteStartElement("numFmt", MainNs);
            w.WriteAttributeString("numFmtId", id.ToString(CultureInfo.InvariantCulture));
            w.WriteAttributeString("formatCode", code);
            w.WriteEndElement();
        }

        void Font(bool bold, int size, string? color)
        {
            w.WriteStartElement("font", MainNs);
            if (bold) w.WriteElementString("b", MainNs, null);
            Valued("sz", size.ToString(CultureInfo.InvariantCulture));
            if (color is not null)
            {
                w.WriteStartElement("color", MainNs);
                w.WriteAttributeString("rgb", color);
                w.WriteEndElement();
            }
            Valued("name", "Calibri");
            Valued("family", "2");
            w.WriteEndElement();
        }

        void Fill(string pattern, string? color)
        {
            w.WriteStartElement("fill", MainNs);
            w.WriteStartElement("patternFill", MainNs);
            w.WriteAttributeString("patternType", pattern);
            if (color is not null)
            {
                w.WriteStartElement("fgColor", MainNs);
                w.WriteAttributeString("rgb", color);
                w.WriteEndElement();
            }
            w.WriteEndElement();
            w.WriteEndElement();
        }

        void Border(bool top)
        {
            w.WriteStartElement("border", MainNs);
            w.WriteElementString("left", MainNs, null);
            w.WriteElementString("right", MainNs, null);
            w.WriteStartElement("top", MainNs);
            if (top)
            {
                w.WriteAttributeString("style", "thin");
                w.WriteStartElement("color", MainNs);
                w.WriteAttributeString("rgb", "FF94A3B8");
                w.WriteEndElement();
            }
            w.WriteEndElement();
            w.WriteElementString("bottom", MainNs, null);
            w.WriteElementString("diagonal", MainNs, null);
            w.WriteEndElement();
        }

        void Xf(int numFmt, int font, int fill, int border, bool alignRight, bool inCellStyle = false)
        {
            w.WriteStartElement("xf", MainNs);
            w.WriteAttributeString("numFmtId", numFmt.ToString(CultureInfo.InvariantCulture));
            w.WriteAttributeString("fontId", font.ToString(CultureInfo.InvariantCulture));
            w.WriteAttributeString("fillId", fill.ToString(CultureInfo.InvariantCulture));
            w.WriteAttributeString("borderId", border.ToString(CultureInfo.InvariantCulture));
            if (!inCellStyle)
            {
                w.WriteAttributeString("xfId", "0");
                if (numFmt != 0) w.WriteAttributeString("applyNumberFormat", "1");
                if (font != 0) w.WriteAttributeString("applyFont", "1");
                if (fill != 0) w.WriteAttributeString("applyFill", "1");
                if (border != 0) w.WriteAttributeString("applyBorder", "1");
            }
            if (alignRight)
            {
                w.WriteAttributeString("applyAlignment", "1");
                w.WriteStartElement("alignment", MainNs);
                w.WriteAttributeString("horizontal", "right");
                w.WriteEndElement();
            }
            w.WriteEndElement();
        }

        void Valued(string name, string value)
        {
            w.WriteStartElement(name, MainNs);
            w.WriteAttributeString("val", value);
            w.WriteEndElement();
        }
    }

    private static void Worksheet(XmlWriter w, Sheet sheet)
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

    // A1, B1... Z1, AA1.
    public static string Ref(int column, int row)
    {
        var letters = string.Empty;
        for (var n = column + 1; n > 0; n = (n - 1) / 26)
            letters = (char)('A' + (n - 1) % 26) + letters;
        return letters + row.ToString(CultureInfo.InvariantCulture);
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

    private static List<string> UniqueNames(IReadOnlyList<Sheet> sheets)
    {
        var names = new List<string>();
        foreach (var sheet in sheets)
        {
            var clean = string.Concat(sheet.Name.Select(c => InvalidSheetChars.Contains(c) || char.IsControl(c) ? '-' : c)).Trim().Trim('\'');
            if (clean.Length == 0) clean = "Hoja";
            var name = clean[..Math.Min(clean.Length, MaxSheetName)];
            for (var n = 2; names.Contains(name, StringComparer.OrdinalIgnoreCase); n++)
            {
                var suffix = $" ({n})";
                name = clean[..Math.Min(clean.Length, MaxSheetName - suffix.Length)] + suffix;
            }
            names.Add(name);
        }
        return names;
    }
}
