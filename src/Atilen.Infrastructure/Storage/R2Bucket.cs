using Amazon.Runtime;
using Amazon.S3;
using Atilen.Infrastructure.Videos;

namespace Atilen.Infrastructure.Storage;

// Un bucket de Cloudflare R2 por su API compatible con S3 (o, en pruebas, de otro servidor S3): lo común al de los vídeos
// (Videos:Storage:R2) y al de las copias de seguridad (Backup:Store:R2). La clave de acceso nunca va en el repositorio.
public class R2BucketOptions
{
    // Id de la cuenta de Cloudflare: la dirección del bucket es https://<cuenta>[.<jurisdicción>].r2.cloudflarestorage.com.
    public string AccountId { get; set; } = "";

    // "eu" para un bucket creado con la jurisdicción de la Unión Europea (los datos no salen de la UE); vacío si no tiene.
    // Se elige al crear el bucket y no se puede cambiar.
    public string Jurisdiction { get; set; } = "eu";

    public string Bucket { get; set; } = "";

    // Carpeta del entorno dentro del bucket (development, fakedatos, pilot): varios entornos pueden compartir uno sin
    // verse. Cada entorno solo lee, lista y borra lo de su carpeta. Vacío: todo el bucket es de este entorno.
    public string Prefix { get; set; } = "";

    public string AccessKeyId { get; set; } = "";

    public string SecretAccessKey { get; set; } = "";

    // Solo para probar con otro servidor compatible con S3: la dirección con la que el servicio llega a él.
    public string ServiceUrl { get; set; } = "";

    public Uri Endpoint()
    {
        if (!string.IsNullOrWhiteSpace(ServiceUrl)) return new Uri(ServiceUrl.Trim());
        var jurisdiction = string.IsNullOrWhiteSpace(Jurisdiction) ? "" : $".{Jurisdiction.Trim().ToLowerInvariant()}";
        return new Uri($"https://{AccountId.Trim()}{jurisdiction}.r2.cloudflarestorage.com");
    }

    // Lo que va delante de cada clave («fakedatos/»); "" sin carpeta y null si Prefix no vale.
    public string? KeyPrefix()
    {
        var prefix = (Prefix ?? "").Trim().Trim('/');
        if (prefix.Length == 0) return "";
        return prefix.Length <= 60 && VideoKeys.IsSafe(prefix) && prefix.Split('/').All(part => part.All(c => char.IsAsciiDigit(c) || c is >= 'a' and <= 'z' or '-'))
            ? prefix + "/"
            : null;
    }

    // Por qué no se puede usar este bucket; null si se puede. section: dónde va en la configuración, para el mensaje.
    public string? Problem(string section)
    {
        if (string.IsNullOrWhiteSpace(ServiceUrl) && string.IsNullOrWhiteSpace(AccountId))
            return $"falta {section}:AccountId, el id de la cuenta de Cloudflare";
        if (!string.IsNullOrWhiteSpace(ServiceUrl) && !Uri.TryCreate(ServiceUrl.Trim(), UriKind.Absolute, out _))
            return $"{section}:ServiceUrl no es una dirección válida";
        if (string.IsNullOrWhiteSpace(Bucket)) return $"falta {section}:Bucket, el nombre del bucket";
        if (KeyPrefix() is null)
            return $"{section}:Prefix solo admite minúsculas, números y guiones, con «/» entre carpetas (por ejemplo «fakedatos»)";
        if (string.IsNullOrWhiteSpace(AccessKeyId) || string.IsNullOrWhiteSpace(SecretAccessKey))
            return $"faltan {section}:AccessKeyId y SecretAccessKey, la clave de acceso al bucket (user-secrets o variables de entorno)";
        return null;
    }
}

internal static class R2Clients
{
    public static AmazonS3Client Create(R2BucketOptions bucket, Uri? endpoint = null) =>
        new(new BasicAWSCredentials(bucket.AccessKeyId.Trim(), bucket.SecretAccessKey.Trim()), Config(endpoint ?? bucket.Endpoint()));

    private static AmazonS3Config Config(Uri endpoint) => new()
    {
        ServiceURL = endpoint.ToString(),
        // R2 firma con la región «auto»; las direcciones con el bucket en la ruta valen en R2 y en cualquier servidor S3.
        AuthenticationRegion = "auto",
        ForcePathStyle = true,
        // Las sumas de comprobación que el SDK añade por defecto desde 2025 no las admiten todos los servidores S3: solo
        // cuando la operación las exige.
        RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
        ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED,
        Timeout = TimeSpan.FromMinutes(5),
    };
}
