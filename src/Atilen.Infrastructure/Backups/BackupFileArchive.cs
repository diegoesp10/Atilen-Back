using System.Formats.Tar;

namespace Atilen.Infrastructure.Backups;

// Una carpeta de ficheros que entra en la copia, con la etiqueta que lleva delante en el archivo («data/crests/…»,
// «claves/…»): al restaurar vuelve a la carpeta que tenga esa etiqueta, aunque haya cambiado de ruta.
internal sealed record BackupSource(string Label, string Path);

internal sealed record FileArchiveSummary(int Files, long Bytes, IReadOnlyList<string> Skipped);

// Los ficheros de una copia, en un .tar sin comprimir: lo comprime el cifrado (BackupCipher).
internal static class BackupFileArchive
{
    public const string KeysLabel = "claves";

    // Las carpetas de ficheros de la copia según la configuración: las de Backup:Files (relativas a la carpeta de la API) y
    // la de las claves de Data Protection, si la hay. La etiqueta es el nombre de la carpeta («data»), sin «/» (en el
    // archivo va delante de la primera); si dos se llaman igual, la segunda lleva «-2».
    public static IReadOnlyList<BackupSource> Sources(BackupOptions options, string? keysDirectory)
    {
        var sources = new List<BackupSource>();
        foreach (var entry in options.Files.Where(entry => !string.IsNullOrWhiteSpace(entry)))
        {
            var path = Path.GetFullPath(entry.Trim());
            var name = Path.GetFileName(path.TrimEnd('/', '\\'));
            var label = name;
            for (var n = 2; label == KeysLabel || sources.Any(s => s.Label == label); n++) label = $"{name}-{n}";
            sources.Add(new BackupSource(label, path));
        }
        if (!string.IsNullOrWhiteSpace(keysDirectory)) sources.Add(new BackupSource(KeysLabel, Path.GetFullPath(keysDirectory.Trim())));
        return sources;
    }

    public static IReadOnlyList<string> Excluded(BackupOptions options) =>
        [.. options.ExcludeFiles.Where(entry => !string.IsNullOrWhiteSpace(entry)).Select(entry => Path.GetFullPath(entry.Trim()))];

    // Un fichero que no se puede leer (lo está escribiendo otro proceso, o ha desaparecido entre listar y copiar) no para la
    // copia: queda en Skipped y la ejecución lo enseña como aviso.
    public static async Task<FileArchiveSummary> CreateAsync(
        string target, IReadOnlyList<BackupSource> sources, IReadOnlyList<string> excluded, CancellationToken cancellationToken)
    {
        var files = 0;
        long bytes = 0;
        var skipped = new List<string>();
        await using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20, useAsync: true);
        await using var tar = new TarWriter(output, TarEntryFormat.Pax, leaveOpen: true);
        foreach (var source in sources.Where(s => Directory.Exists(s.Path)))
        {
            foreach (var file in Directory.EnumerateFiles(source.Path, "*", SearchOption.AllDirectories))
            {
                if (excluded.Any(folder => Inside(file, folder))) continue;
                var name = $"{source.Label}/{Path.GetRelativePath(source.Path, file).Replace('\\', '/')}";
                try
                {
                    var length = new FileInfo(file).Length;
                    await tar.WriteEntryAsync(file, name, cancellationToken);
                    files++;
                    bytes += length;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    skipped.Add($"{name}: {ex.Message}");
                }
            }
        }
        return new FileArchiveSummary(files, bytes, skipped);
    }

    // Cuántos ficheros trae un archivo y cuánto ocupan, sin sacarlos (la prueba de restauración).
    public static async Task<FileArchiveSummary> InspectAsync(string archive, CancellationToken cancellationToken)
    {
        var files = 0;
        long bytes = 0;
        await using var input = File.OpenRead(archive);
        await using var reader = new TarReader(input);
        while (await reader.GetNextEntryAsync(copyData: false, cancellationToken) is { } entry)
        {
            if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile)) continue;
            files++;
            bytes += entry.Length;
        }
        return new FileArchiveSummary(files, bytes, []);
    }

    // Saca cada fichero a la carpeta de su etiqueta (sustituye los que ya estén). Lo de una etiqueta sin carpeta en esta
    // configuración, o con una ruta que se saldría de ella, se queda fuera y se cuenta en Skipped.
    public static async Task<FileArchiveSummary> ExtractAsync(string archive, IReadOnlyList<BackupSource> targets, CancellationToken cancellationToken)
    {
        var roots = targets.ToDictionary(t => t.Label, t => Path.GetFullPath(t.Path), StringComparer.Ordinal);
        var files = 0;
        long bytes = 0;
        var skipped = new List<string>();
        await using var input = File.OpenRead(archive);
        await using var reader = new TarReader(input);
        while (await reader.GetNextEntryAsync(copyData: false, cancellationToken) is { } entry)
        {
            if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile)) continue;
            var destination = Destination(entry.Name, roots);
            if (destination is null)
            {
                skipped.Add(entry.Name);
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            await entry.ExtractToFileAsync(destination, overwrite: true, cancellationToken);
            files++;
            bytes += entry.Length;
        }
        return new FileArchiveSummary(files, bytes, skipped);
    }

    private static string? Destination(string name, Dictionary<string, string> roots)
    {
        var slash = name.IndexOf('/');
        if (slash <= 0 || !roots.TryGetValue(name[..slash], out var root)) return null;
        var destination = Path.GetFullPath(Path.Combine(root, name[(slash + 1)..]));
        return Inside(destination, root) ? destination : null;
    }

    private static bool Inside(string path, string folder) =>
        path.StartsWith(folder.TrimEnd('/', '\\') + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(folder.TrimEnd('/', '\\') + Path.AltDirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
}
