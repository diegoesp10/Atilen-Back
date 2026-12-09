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

    internal static class Style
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
            Entry(zip, "[Content_Types].xml", w => XlsxPackageParts.ContentTypes(w, sheets.Count));
            Entry(zip, "_rels/.rels", XlsxPackageParts.RootRelations);
            Entry(zip, "xl/workbook.xml", w => XlsxPackageParts.Workbook(w, names));
            Entry(zip, "xl/_rels/workbook.xml.rels", w => XlsxPackageParts.WorkbookRelations(w, sheets.Count));
            Entry(zip, "xl/styles.xml", XlsxStylesheet.Styles);
            for (var i = 0; i < sheets.Count; i++)
            {
                var sheet = sheets[i];
                Entry(zip, $"xl/worksheets/sheet{i + 1}.xml", w => XlsxWorksheet.Worksheet(w, sheet));
            }
        }
        return buffer.ToArray();
    }

    internal const string MainNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    internal const string RelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    internal const string PackageRelNs = "http://schemas.openxmlformats.org/package/2006/relationships";

    private static void Entry(ZipArchive zip, string path, Action<XmlWriter> write)
    {
        var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
        using var stream = entry.Open();
        using var writer = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = new UTF8Encoding(false) });
        writer.WriteStartDocument(standalone: true);
        write(writer);
        writer.WriteEndDocument();
    }

    // A1, B1... Z1, AA1.
    public static string Ref(int column, int row)
    {
        var letters = string.Empty;
        for (var n = column + 1; n > 0; n = (n - 1) / 26)
            letters = (char)('A' + (n - 1) % 26) + letters;
        return letters + row.ToString(CultureInfo.InvariantCulture);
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
