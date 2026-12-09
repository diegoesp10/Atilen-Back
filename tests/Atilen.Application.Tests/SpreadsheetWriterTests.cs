using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using Atilen.Application.Common.Spreadsheets;

namespace Atilen.Application.Tests;

// Los archivos para hojas de cálculo: el libro de Excel tiene que abrirse (XML válido en cada parte, nombres de hoja que
// Excel admite) y llevar las cifras como números; el CSV, como lo abre un Excel en español.
public class SpreadsheetWriterTests
{
    private static readonly SheetColumn[] Columns =
    [
        new("Fecha", CellKind.DateTime), new("Partido"), new("Personas", CellKind.Integer), new("Recaudación", CellKind.Money),
    ];

    private static readonly IReadOnlyList<object?>[] Rows =
    [
        [new DateTime(2026, 11, 27, 18, 30, 0), "CD Vallobín - Real Titánico", 230, 750m],
        [new DateTime(2026, 11, 29, 17, 0, 0), "=HYPERLINK(\"x\")", 40, 150.5m],
    ];

    [Fact]
    public void Columns_get_letters_like_excel()
    {
        Assert.Equal(["A1", "Z1", "AA2", "AZ3", "ZZ1", "AAA1"],
            new[] { XlsxWriter.Ref(0, 1), XlsxWriter.Ref(25, 1), XlsxWriter.Ref(26, 2), XlsxWriter.Ref(51, 3), XlsxWriter.Ref(701, 1), XlsxWriter.Ref(702, 1) });
    }

    [Fact]
    public void The_workbook_is_valid_xml_with_numbers_dates_and_a_live_total()
    {
        var content = XlsxWriter.Write([new Sheet("Partidos", [new SheetTable(Columns, Rows, ["Total", null, SheetSum.Instance, SheetSum.Instance])], "Taquilla", "Temporada 2026/2027")]);

        var book = XlsxBook.Read(content);
        var sheet = book.Sheet(1);
        Assert.Equal(["Partidos"], book.SheetNames);
        Assert.Contains("Taquilla", sheet.Texts);
        // Título, subtítulo, línea en blanco y la cabecera en la 4: los datos de la 5 a la 6 y el total en la 7.
        Assert.Equal("230", sheet.Value("C5"));
        Assert.Equal("150.5", sheet.Value("D6"));
        Assert.Equal("46353.77083333", sheet.Value("A5"));
        Assert.Equal("SUBTOTAL(109,C5:C6)", sheet.Formula("C7"));
        Assert.Equal("270", sheet.Value("C7"));
        Assert.Contains("ref=\"A4:D6\"", sheet.Xml, StringComparison.Ordinal);
        Assert.Contains("ySplit=\"4\"", sheet.Xml, StringComparison.Ordinal);
        // En Excel una fórmula escrita como texto se queda en texto: no hace falta protegerla como en el CSV.
        Assert.Contains("=HYPERLINK(\"x\")", sheet.Texts);
    }

    [Fact]
    public void Text_that_does_not_fit_in_xml_is_dropped_but_emojis_stay()
    {
        var content = XlsxWriter.Write([new Sheet("Hoja", [new SheetTable([new("Notas")], [["Lluvia\u0001 y frío ⚽ 🏟️"]])])]);

        Assert.Contains("Lluvia y frío ⚽ 🏟️", XlsxBook.Read(content).Sheet(1).Texts);
    }

    [Fact]
    public void Sheet_names_are_the_ones_excel_accepts_and_never_repeat()
    {
        var table = new SheetTable([new("A")], []);
        var content = XlsxWriter.Write([new Sheet("Partidos: 2026/2027", [table]), new Sheet(new string('x', 40), [table]), new Sheet(new string('x', 40), [table])]);

        Assert.Equal(["Partidos- 2026-2027", new string('x', 31), new string('x', 27) + " (2)"], XlsxBook.Read(content).SheetNames);
    }

    [Fact]
    public void The_csv_is_for_a_spanish_excel_with_the_totals_after_a_blank_line()
    {
        var csv = Encoding.UTF8.GetString(CsvWriter.Write(new SheetTable(Columns, Rows, ["Total", null, SheetSum.Instance, SheetSum.Instance])));

        Assert.StartsWith("﻿", csv, StringComparison.Ordinal);
        // Cada línea acaba en \r\n, también cuando la API corre en Linux: ningún \n suelto.
        Assert.DoesNotContain('\n', csv.Replace("\r\n", string.Empty, StringComparison.Ordinal));
        Assert.EndsWith("\r\n", csv, StringComparison.Ordinal);
        Assert.Equal(
            [
                "Fecha;Partido;Personas;Recaudación",
                "27/11/2026 18:30;CD Vallobín - Real Titánico;230;750,00",
                "29/11/2026 17:00;\"'=HYPERLINK(\"\"x\"\")\";40;150,50",
                "",
                "Total;;270;900,50",
            ],
            csv.TrimStart('﻿').Split("\r\n", StringSplitOptions.None).Where((l, i) => i < 5));
    }
}

// Lee un .xlsx para las pruebas: los nombres de las hojas y, de cada una, sus textos, sus valores y fórmulas por celda.
internal sealed class XlsxBook(IReadOnlyDictionary<string, XDocument> parts)
{
    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    public IReadOnlyList<string> SheetNames =>
        parts["xl/workbook.xml"].Descendants(Main + "sheet").Select(s => (string)s.Attribute("name")!).ToList();

    public static XlsxBook Read(byte[] content)
    {
        using var zip = new ZipArchive(new MemoryStream(content), ZipArchiveMode.Read);
        var parts = new Dictionary<string, XDocument>();
        foreach (var entry in zip.Entries)
        {
            using var stream = entry.Open();
            // Cada parte tiene que ser XML válido: si no, Excel no abre el libro.
            parts[entry.FullName] = XDocument.Load(stream);
        }
        Assert.Contains("[Content_Types].xml", parts.Keys);
        Assert.Contains("xl/styles.xml", parts.Keys);
        return new XlsxBook(parts);
    }

    public XlsxSheet Sheet(int number) => new(parts[$"xl/worksheets/sheet{number}.xml"]);
}

internal sealed class XlsxSheet(XDocument xml)
{
    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    public string Xml { get; } = xml.ToString(SaveOptions.DisableFormatting);

    private IEnumerable<XElement> Cells => xml.Descendants(Main + "c");

    public IReadOnlyList<string> Texts => Cells.SelectMany(c => c.Descendants(Main + "t")).Select(t => t.Value).ToList();

    public IReadOnlyList<string> Formulas => Cells.Select(c => c.Element(Main + "f")?.Value).OfType<string>().ToList();

    public string? Value(string reference) => Cell(reference)?.Element(Main + "v")?.Value;

    public string? Formula(string reference) => Cell(reference)?.Element(Main + "f")?.Value;

    // El valor de la celda a la derecha (o skip celdas más allá) de la primera con ese texto.
    public string? ValueRightOf(string text, int skip = 0)
    {
        var cell = Cells.First(c => c.Descendants(Main + "t").Any(t => t.Value == text));
        return cell.ElementsAfterSelf(Main + "c").Skip(skip).First().Element(Main + "v")?.Value;
    }

    private XElement? Cell(string reference) => Cells.FirstOrDefault(c => (string?)c.Attribute("r") == reference);
}
