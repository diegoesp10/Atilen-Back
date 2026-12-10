using System.Net.Http.Headers;

namespace Atilen.Api.Tests.Isolation;

// Ficheros pequeños de verdad para las subidas: una imagen PNG de 1 × 1 y un PDF mínimo.
public sealed record SampleFile(string Name, string ContentType, byte[] Bytes)
{
    public static readonly SampleFile Png = new("foto.png", "image/png", Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg=="));

    public static readonly SampleFile Pdf = new("informe.pdf", "application/pdf", System.Text.Encoding.ASCII.GetBytes(
        "%PDF-1.4\n1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n2 0 obj<</Type/Pages/Kids[3 0 R]/Count 1>>endobj\n3 0 obj<</Type/Page/Parent 2 0 R/MediaBox[0 0 10 10]>>endobj\ntrailer<</Root 1 0 R>>\n%%EOF\n"));

    public HttpContent Content(string field, IEnumerable<(string Name, string Value)> form)
    {
        var file = new ByteArrayContent(Bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(ContentType);
        var content = new MultipartFormDataContent { { file, field, Name } };
        foreach (var (name, value) in form)
            content.Add(new StringContent(value), name);
        return content;
    }
}
