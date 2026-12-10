using Atilen.Domain.Common;

namespace Atilen.Application.Common;

// El tipo que manda el navegador se puede inventar: el PDF tiene que empezar como un PDF y la imagen como una imagen.
public static class DocumentSignature
{
    public static bool Matches(ReadOnlySpan<byte> data, string contentType) =>
        contentType.Equals(DocumentFiles.Pdf, StringComparison.OrdinalIgnoreCase)
            ? data.StartsWith("%PDF-"u8)
            : ImageSignature.Matches(data, contentType);
}
