using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Atilen.Infrastructure.Backups;

internal sealed record BackupReport(string Summary, IReadOnlyList<string> Warnings);

// Una copia: el .bak de cada base (SQL Server lo escribe en la raíz de la carpeta de las copias), los ficheros en un .tar,
// todo comprimido y cifrado en «copias/<fecha>/», el índice, y la subida al almacén con el índice el último (una copia
// sin índice no terminó y nunca se restaura). Al acabar, salga bien o mal, la carpeta se queda vacía.
internal sealed class BackupRunner(
    BackupTargets targets,
    IBackupStore store,
    BackupGate gate,
    IOptions<BackupOptions> options,
    TimeProvider clock,
    ILogger<BackupRunner> logger)
{
    public const string LocalFolder = "copias";
    public const string FilesArchive = "ficheros.tar";
    public const string Encrypted = ".cifrado";

    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

    public async Task<BackupReport> RunAsync(Action<string> step, CancellationToken cancellationToken)
    {
        using var _ = await gate.EnterAsync(cancellationToken);
        var key = options.Value.Key();
        var started = clock.GetUtcNow();
        var watch = Stopwatch.StartNew();

        var tier = BackupRetention.Classify(started, await BackupRuns.ListAsync(store, targets.Environment, cancellationToken));
        var run = BackupRun.Create(tier, targets.Environment, started);
        var folder = Directory.CreateDirectory(targets.Work(LocalFolder, run.Stamp)).FullName;
        var warnings = new List<string>();
        var scratch = new List<string>();
        try
        {
            var databases = new List<BackupManifestDatabase>();
            string? server = null;
            foreach (var database in targets.Databases)
            {
                step($"Copiando la base {database.Name}");
                server ??= await DescribeServerAsync(database, cancellationToken);
                var bak = $"{run.Stamp}-{database.Name}.bak";
                var bakPath = targets.Work(bak);
                scratch.Add(bakPath);
                await SqlServerBackups.BackupAsync(database.ConnectionString, database.Name, targets.Sql(bak), cancellationToken);
                var contents = await SqlServerBackups.ContentsAsync(database.ConnectionString, database.Name, cancellationToken);

                step($"Cifrando la copia de {database.Name}");
                var file = $"{database.Name}.bak{Encrypted}";
                var stored = Path.Combine(folder, file);
                await BackupCipher.EncryptFileAsync(bakPath, stored, key, cancellationToken);
                databases.Add(new BackupManifestDatabase(
                    database.Role, database.Name, file, new FileInfo(bakPath).Length, new FileInfo(stored).Length,
                    await BackupManifest.HashAsync(stored, cancellationToken), contents.LastMigration, contents.Tables));
                Delete(bakPath);
            }

            BackupManifestFiles? files = null;
            if (targets.Sources.Count > 0)
            {
                step("Copiando los ficheros");
                var tar = Path.Combine(folder, FilesArchive);
                scratch.Add(tar);
                var archived = await BackupFileArchive.CreateAsync(tar, targets.Sources, targets.Excluded, cancellationToken);
                warnings.AddRange(archived.Skipped.Select(s => $"Fichero sin copiar: {s}"));
                var file = FilesArchive + Encrypted;
                var stored = Path.Combine(folder, file);
                await BackupCipher.EncryptFileAsync(tar, stored, key, cancellationToken);
                files = new BackupManifestFiles(file, archived.Files, archived.Bytes, new FileInfo(stored).Length,
                    await BackupManifest.HashAsync(stored, cancellationToken), [.. targets.Sources.Select(s => s.Label)]);
                Delete(tar);
            }

            var manifest = new BackupManifest(BackupManifest.CurrentVersion, targets.Environment, started, Math.Round(watch.Elapsed.TotalSeconds, 1),
                BackupCipher.KeyId(key), server ?? "", databases, files);
            await manifest.WriteAsync(Path.Combine(folder, BackupRuns.ManifestFile), cancellationToken);

            step($"Guardando la copia en {store.Description}");
            foreach (var file in databases.Select(d => d.File).Concat(files is null ? [] : [files.File]))
                await store.UploadAsync(run.Key(file), Path.Combine(folder, file), cancellationToken);
            await store.UploadAsync(run.Key(BackupRuns.ManifestFile), Path.Combine(folder, BackupRuns.ManifestFile), cancellationToken);

            var pruned = await store.PruneAsync(clock.GetUtcNow(), cancellationToken);

            logger.LogInformation("Copia de seguridad {Folder} guardada en {Store}", run.Folder, store.Description);
            return new BackupReport(Describe(run, manifest, watch.Elapsed, pruned), warnings);
        }
        finally
        {
            // Lo que quedara a medias en el almacén de una copia que no terminó, sin su índice, lo borra su caducidad.
            foreach (var path in scratch) Delete(path);
            TryDeleteDirectory(folder);
        }
    }

    private static async Task<string> DescribeServerAsync(BackupDatabase database, CancellationToken cancellationToken)
    {
        var info = await SqlServerBackups.ServerInfoAsync(database.ConnectionString, cancellationToken);
        return $"SQL Server {info.Version} ({info.Edition})";
    }

    private string Describe(BackupRun run, BackupManifest manifest, TimeSpan elapsed, int pruned)
    {
        var tier = run.Tier switch
        {
            BackupTier.Monthly => "mensual",
            BackupTier.Weekly => "semanal",
            _ => "reciente",
        };
        var parts = new List<string>
        {
            $"Copia {tier}: {manifest.Databases.Count} {(manifest.Databases.Count == 1 ? "base" : "bases")} ({string.Join(", ", manifest.Databases.Select(d => $"{d.Name} {Size(d.BackupBytes)}"))})",
        };
        if (manifest.Files is { } files) parts.Add(string.Create(Spanish, $"{files.Count:N0} ficheros ({Size(files.Bytes)})"));
        parts.Add($"{Size(manifest.StoredBytes)} cifrado en {store.Description}");
        if (!store.OffSite) parts.Add("en este mismo equipo: no sirve si se pierde el equipo");
        if (pruned > 0) parts.Add($"{pruned} {(pruned == 1 ? "copia caducada borrada" : "copias caducadas borradas")}");
        parts.Add(Duration(elapsed));
        return string.Join("; ", parts);
    }

    internal static string Duration(TimeSpan elapsed) => elapsed < TimeSpan.FromMinutes(1)
        ? $"{Math.Max(1, (int)Math.Round(elapsed.TotalSeconds))} s"
        : $"{(int)Math.Round(elapsed.TotalMinutes, MidpointRounding.AwayFromZero)} min";

    private void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "No se pudo borrar {Path}", path);
        }
    }

    private void Delete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "No se pudo borrar {Path}", path);
        }
    }

    internal static string Size(long bytes) => bytes switch
    {
        >= 1L << 30 => string.Create(Spanish, $"{bytes / (double)(1L << 30):0.0} GB"),
        >= 1L << 20 => string.Create(Spanish, $"{bytes / (double)(1L << 20):0} MB"),
        _ => string.Create(Spanish, $"{Math.Max(1, bytes / 1024)} KB"),
    };
}

// Una copia o una prueba de restauración a la vez en este proceso: las dos cargan el mismo SQL Server y la misma carpeta.
internal sealed class BackupGate : IDisposable
{
    private readonly SemaphoreSlim _semaphore = new(1, 1);

    public void Dispose() => _semaphore.Dispose();

    public async Task<IDisposable> EnterAsync(CancellationToken cancellationToken)
    {
        await _semaphore.WaitAsync(cancellationToken);
        return new Release(_semaphore);
    }

    private sealed class Release(SemaphoreSlim semaphore) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0) semaphore.Release();
        }
    }
}
