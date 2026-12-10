using System.Text;

namespace Atilen.Domain.Common;

// Lo común de los documentos que suben las cuentas (informes de una lesión, títulos del cuerpo técnico): PDF o imagen, y
// un nombre que se pueda enseñar y poner en la cabecera de la descarga sin riesgo.
public static class DocumentFiles
{
    public const string Pdf = "application/pdf";

    public static readonly IReadOnlySet<string> ContentTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        Pdf, "image/jpeg", "image/png", "image/webp",
    };

    // El nombre lo pone el navegador del que sube: sin carpetas, sin caracteres de control ni comillas (va en la cabecera
    // de la descarga) y recortado sin perder la extensión. Si no queda nada, uno genérico por el tipo.
    public static string SafeName(string? fileName, string contentType, int maxLength)
    {
        var name = Path.GetFileName((fileName ?? string.Empty).Replace('\\', '/').Split('/')[^1]);
        var clean = new StringBuilder(name.Length);
        foreach (var c in name)
        {
            if (char.IsControl(c)) clean.Append(' ');
            else if (c is not ('"' or '<' or '>' or '|' or '*' or '?' or ':')) clean.Append(c);
        }
        name = string.Join(' ', clean.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries)).Trim('.', ' ');

        if (name.Length == 0)
            name = contentType.Equals(Pdf, StringComparison.OrdinalIgnoreCase) ? "documento.pdf" : "imagen";

        if (name.Length <= maxLength) return name;

        var extension = Path.GetExtension(name);
        if (extension.Length > 10) extension = string.Empty;
        return name[..(maxLength - extension.Length)].TrimEnd() + extension;
    }
}
