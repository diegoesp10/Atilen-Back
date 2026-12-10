using System.Net;
using Amazon.S3;
using Amazon.S3.Model;
using Amazon.S3.Transfer;
using Atilen.Infrastructure.Storage;

namespace Atilen.Infrastructure.Backups;

// Dónde quedan las copias. Las claves van con «/» («semanales/production/2026-12-13_033000Z/manifiesto.json»).
internal interface IBackupStore
{
    // Para el resumen de cada ejecución: «R2 atilen-copias» o «la carpeta D:\Copias».
    string Description { get; }

    // false si las copias se quedan en el mismo equipo (una carpeta): sirve contra un borrado o una base dañada, no contra
    // perder el equipo.
    bool OffSite { get; }

    Task UploadAsync(string key, string localPath, CancellationToken cancellationToken);

    Task DownloadAsync(string key, string localPath, CancellationToken cancellationToken);

    Task<IReadOnlyList<string>> ListAsync(string prefix, CancellationToken cancellationToken);

    // Borra lo que ha pasado su tiempo (BackupRetention). En R2 lo hacen las reglas del bucket (infra/r2) y aquí no se
    // borra nada: la clave de las copias no necesita poder borrar.
    Task<int> PruneAsync(DateTimeOffset now, CancellationToken cancellationToken);
}

internal sealed class FolderBackupStore(string folder) : IBackupStore
{
    private string Root => Path.GetFullPath(folder);

    public string Description => $"la carpeta {Root}";

    public bool OffSite => false;

    public async Task UploadAsync(string key, string localPath, CancellationToken cancellationToken)
    {
        var target = Resolve(key);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        // A un nombre provisional y luego al suyo: una copia a medias nunca parece terminada.
        var partial = target + ".parcial";
        await using (var source = File.OpenRead(localPath))
        await using (var output = File.Create(partial))
            await source.CopyToAsync(output, cancellationToken);
        File.Move(partial, target, overwrite: true);
    }

    public async Task DownloadAsync(string key, string localPath, CancellationToken cancellationToken)
    {
        var source = Resolve(key);
        if (!File.Exists(source)) throw new FileNotFoundException($"La copia no tiene «{key}».", key);
        await using var input = File.OpenRead(source);
        await using var output = File.Create(localPath);
        await input.CopyToAsync(output, cancellationToken);
    }

    public Task<IReadOnlyList<string>> ListAsync(string prefix, CancellationToken cancellationToken)
    {
        var start = Resolve(prefix.TrimEnd('/'));
        IReadOnlyList<string> keys = Directory.Exists(start)
            ? [.. Directory.EnumerateFiles(start, "*", SearchOption.AllDirectories)
                .Where(file => !file.EndsWith(".parcial", StringComparison.Ordinal))
                .Select(file => Path.GetRelativePath(Root, file).Replace('\\', '/'))]
            : [];
        return Task.FromResult(keys);
    }

    public async Task<int> PruneAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var removed = 0;
        foreach (var run in BackupRuns.Parse(await ListAsync("", cancellationToken)))
        {
            if (now - run.At <= BackupRetention.Keep(run.Tier)) continue;
            var directory = Resolve(run.Folder);
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
            removed++;
        }
        return removed;
    }

    private string Resolve(string key)
    {
        var path = Path.GetFullPath(Path.Combine(Root, key.Replace('/', Path.DirectorySeparatorChar)));
        if (path != Root && !path.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Clave de copia fuera de la carpeta: {key}");
        return path;
    }
}

// Un bucket de R2 solo para las copias, en la UE, con su propia clave (solo leer y escribir objetos de ese bucket).
internal sealed class R2BackupStore : IBackupStore, IDisposable
{
    private const long PartSize = 64L << 20;

    private readonly AmazonS3Client _client;
    private readonly string _bucket;
    private readonly bool _https;

    public R2BackupStore(R2BucketOptions options)
    {
        _client = R2Clients.Create(options);
        _bucket = options.Bucket.Trim();
        _https = options.Endpoint().Scheme == Uri.UriSchemeHttps;
    }

    public string Description => $"R2 {_bucket}";

    public bool OffSite => true;

    public async Task UploadAsync(string key, string localPath, CancellationToken cancellationToken)
    {
        using var transfer = new TransferUtility(_client);
        await transfer.UploadAsync(new TransferUtilityUploadRequest
        {
            BucketName = _bucket,
            Key = key,
            FilePath = localPath,
            ContentType = "application/octet-stream",
            PartSize = PartSize,
            DisablePayloadSigning = _https,
        }, cancellationToken);
    }

    public async Task DownloadAsync(string key, string localPath, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await _client.GetObjectAsync(_bucket, key, cancellationToken);
            await response.WriteResponseStreamToFileAsync(localPath, append: false, cancellationToken);
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            throw new FileNotFoundException($"La copia no tiene «{key}».", key, ex);
        }
    }

    public async Task<IReadOnlyList<string>> ListAsync(string prefix, CancellationToken cancellationToken)
    {
        var keys = new List<string>();
        var request = new ListObjectsV2Request { BucketName = _bucket, Prefix = prefix };
        ListObjectsV2Response response;
        do
        {
            response = await _client.ListObjectsV2Async(request, cancellationToken);
            keys.AddRange((response.S3Objects ?? []).Select(o => o.Key));
            request.ContinuationToken = response.NextContinuationToken;
        }
        while (response.IsTruncated == true);
        return keys;
    }

    public Task<int> PruneAsync(DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult(0);

    public void Dispose() => _client.Dispose();
}
