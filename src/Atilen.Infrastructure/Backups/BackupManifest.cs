using System.Security.Cryptography;
using System.Text.Json;

namespace Atilen.Infrastructure.Backups;

// El índice de una copia (manifiesto.json, sin cifrar y sin datos personales): qué archivos lleva, su huella SHA-256 para
// comprobarlos al bajarlos, con qué clave se cifraron (su huella, nunca la clave) y lo que tenía cada base al copiarla
// (filas por tabla y última migración), con lo que se compara la prueba de restauración.
internal sealed record BackupManifest(
    int Version,
    string Environment,
    DateTimeOffset CreatedAt,
    double Seconds,
    string KeyId,
    string SqlServer,
    IReadOnlyList<BackupManifestDatabase> Databases,
    BackupManifestFiles? Files)
{
    public const int CurrentVersion = 1;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public long StoredBytes => Databases.Sum(d => d.StoredBytes) + (Files?.StoredBytes ?? 0);

    public async Task WriteAsync(string path, CancellationToken cancellationToken)
    {
        await using var output = File.Create(path);
        await JsonSerializer.SerializeAsync(output, this, Json, cancellationToken);
    }

    public static async Task<BackupManifest> ReadAsync(string path, CancellationToken cancellationToken)
    {
        await using var input = File.OpenRead(path);
        var manifest = await JsonSerializer.DeserializeAsync<BackupManifest>(input, Json, cancellationToken)
            ?? throw new BackupIntegrityException("el índice de la copia está vacío");
        if (manifest.Version > CurrentVersion)
            throw new BackupIntegrityException($"la copia es de una versión más nueva de Atilen (índice v{manifest.Version})");
        return manifest;
    }

    public static async Task<string> HashAsync(string path, CancellationToken cancellationToken)
    {
        await using var input = File.OpenRead(path);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(input, cancellationToken));
    }
}

internal sealed record BackupManifestDatabase(
    string Role,
    string Name,
    string File,
    long BackupBytes,
    long StoredBytes,
    string Sha256,
    string? LastMigration,
    IReadOnlyDictionary<string, long> Tables);

internal sealed record BackupManifestFiles(
    string File,
    int Count,
    long Bytes,
    long StoredBytes,
    string Sha256,
    IReadOnlyList<string> Labels);
