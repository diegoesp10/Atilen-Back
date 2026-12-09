using System.Globalization;
using System.Xml;
using static Atilen.Application.Common.Spreadsheets.XlsxWriter;

namespace Atilen.Application.Common.Spreadsheets;

// xl/styles.xml: los formatos, las fuentes, los rellenos y los bordes, y los estilos de celda que usan las hojas
// (XlsxWriter.Style).
internal static class XlsxStylesheet
{
    // Formatos propios desde el 164 (los anteriores son de Excel): euros con miles y dos decimales, y fecha con hora.
    public static void Styles(XmlWriter w)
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
}
