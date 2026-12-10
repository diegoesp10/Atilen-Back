using Atilen.Application.Abstractions.Videos;
using Atilen.Infrastructure.Storage;
using Microsoft.Extensions.Options;

namespace Atilen.Infrastructure.Videos;

// Dónde se guardan los vídeos: siempre en un bucket de Cloudflare R2 (sección Videos:Storage:R2 de
// appsettings.{Entorno}.json del servicio de vídeo, que es el único que toca los archivos). En el servidor solo queda la
// carpeta de trabajo de la compresión (Videos:Directory). La clave de acceso nunca va en el repositorio (user-secrets, o
// TT_R2_ACCESS_KEY_ID y TT_R2_SECRET_ACCESS_KEY del .env, que compose.yaml pasa como Videos__Storage__R2__AccessKeyId y
// Videos__Storage__R2__SecretAccessKey).
public sealed class VideoStorageOptions
{
    public const string SectionName = "Videos:Storage";
    public const string R2Provider = "r2";

    public R2StorageOptions R2 { get; set; } = new();

    // Por qué no se puede arrancar con esta configuración; null si se puede.
    public string? Problem(int chunkSizeMb)
    {
        var r2 = R2;
        if (r2.Problem("Videos:Storage:R2") is { } problem) return problem;
        if (!string.IsNullOrWhiteSpace(r2.PublicServiceUrl) && !Uri.TryCreate(r2.PublicServiceUrl.Trim(), UriKind.Absolute, out _))
            return "Videos:Storage:R2:PublicServiceUrl no es una dirección válida";
        // R2, como S3, pide que cada parte de una subida por partes mida al menos 5 MiB (menos la última): cada trozo de la
        // subida es una parte.
        if (chunkSizeMb < 5) return "con R2, Videos:ChunkSizeMb tiene que ser de 5 o más (cada trozo es una parte de la subida a R2)";
        return null;
    }
}

// Con una configuración que no vale, el servicio no arranca: mejor eso que descubrirlo al subir el primer vídeo.
internal sealed class VideoStorageOptionsValidator(IOptions<VideoOptions> videos) : IValidateOptions<VideoStorageOptions>
{
    public ValidateOptionsResult Validate(string? name, VideoStorageOptions options) =>
        options.Problem(videos.Value.ChunkSizeMb) is { } problem
            ? ValidateOptionsResult.Fail(problem)
            : ValidateOptionsResult.Success;
}

// El bucket de los vídeos, con lo que solo les toca a ellos: los enlaces firmados y la subida por partes.
public sealed class R2StorageOptions : R2BucketOptions
{
    // Si el navegador ve el servidor de pruebas con otra dirección (otro equipo, otro puerto), la que va en los enlaces
    // firmados.
    public string PublicServiceUrl { get; set; } = "";

    // Lo que vale el enlace firmado con el que el navegador ve o descarga un vídeo directamente desde R2: tiene que cubrir un
    // partido entero con pausas (el reproductor pide trozos durante todo ese tiempo).
    public int LinkMinutes { get; set; } = 240;

    // Partes en que se sube a R2 el vídeo comprimido.
    public int PublishPartSizeMb { get; set; } = 64;

    public Uri PublicEndpoint() => string.IsNullOrWhiteSpace(PublicServiceUrl) ? Endpoint() : new Uri(PublicServiceUrl.Trim());
}
