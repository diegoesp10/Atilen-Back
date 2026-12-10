namespace Atilen.Infrastructure.Storage;

// Documentos privados en una carpeta del volumen de datos que no sirve nadie: cada fichero sale solo por la API. La clave
// lleva el dueño y una parte aleatoria, así que no se puede adivinar ni chocar con otra.
internal sealed class FileSystemDocumentStore(string directory)
{
    private static readonly Dictionary<string, string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["application/pdf"] = "pdf",
        ["image/jpeg"] = "jpg",
        ["image/png"] = "png",
        ["image/webp"] = "webp",
    };

    private string Root => Path.GetFullPath(directory);

    public async Task<string> SaveAsync(Guid ownerId, byte[] content, string contentType, CancellationToken cancellationToken)
    {
        if (!Extensions.TryGetValue(contentType, out var extension))
            throw new InvalidOperationException($"Tipo de documento no admitido: {contentType}.");

        Directory.CreateDirectory(Root);
        var key = $"{ownerId:N}-{Guid.NewGuid():N}.{extension}";
        await File.WriteAllBytesAsync(Resolve(key), content, cancellationToken);
        return key;
    }

    public Task<Stream?> OpenReadAsync(string key)
    {
        var path = Resolve(key);
        if (!File.Exists(path)) return Task.FromResult<Stream?>(null);
        Stream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 14, useAsync: true);
        return Task.FromResult<Stream?>(stream);
    }

    public Task DeleteAsync(string key)
    {
        var path = Resolve(key);
        if (File.Exists(path)) File.Delete(path);
        return Task.CompletedTask;
    }

    private string Resolve(string key)
    {
        var path = Path.GetFullPath(Path.Combine(Root, Path.GetFileName(key)));
        if (!path.StartsWith(Root, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Clave de documento no válida.");
        return path;
    }
}
