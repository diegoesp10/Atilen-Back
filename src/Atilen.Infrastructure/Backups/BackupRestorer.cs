using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Atilen.Infrastructure.Backups;

// Lo que se hace con una copia guardada: bajarla del almacén, comprobar su huella y su firma, y restaurarla, de prueba
// (cada semana, en una base aparte que se borra al acabar) o de verdad (desde la línea de órdenes).
internal sealed class BackupRestorer(
    BackupTargets targets,
    IBackupStore store,
    BackupGate gate,
    IOptions<BackupOptions> options,
    ILogger<BackupRestorer> logger)
{
    public const string TestSuffix = "_PruebaCopia";
    private const string DownloadFolder = "restauracion";

    // Una tabla con al menos tantas filas al copiarla no puede llegar vacía (las de pocas filas sí pueden cambiar mientras
    // se hace la copia: la cola de correos, los bloqueos...).
    private const long SignificantRows = 10;

    public Task<IReadOnlyList<BackupRun>> ListAsync(string? environment, CancellationToken cancellationToken) =>
        BackupRuns.ListAsync(store, environment ?? targets.Environment, cancellationToken);

    // La prueba semanal: la última copia de este entorno, bajada del almacén (lo que se usaría si se perdiera el servidor),
    // restaurada en «<base>_PruebaCopia», comprobada con DBCC CHECKDB y comparada con su índice; y el archivo de ficheros,
    // descifrado y contado. Todo lo de la prueba se borra al acabar, salga bien o mal.
    public async Task<BackupReport> TestAsync(Action<string> step, CancellationToken cancellationToken)
    {
        using var _ = await gate.EnterAsync(cancellationToken);
        var runs = await ListAsync(null, cancellationToken);
        var run = runs.Count > 0
            ? runs[^1]
            : throw new InvalidOperationException($"No hay ninguna copia de este entorno en {store.Description} que probar.");

        var warnings = new List<string>();
        var folder = Directory.CreateDirectory(targets.Work(DownloadFolder, run.Stamp)).FullName;
        try
        {
            var manifest = await FetchAsync(run, folder, step, cancellationToken);
            foreach (var database in manifest.Databases)
            {
                var target = targets.Find(database.Role) ?? targets.Databases[0];
                var testName = database.Name + TestSuffix;
                step($"Restaurando {database.Name} de prueba ({testName})");
                await SqlServerBackups.DropAsync(target.ConnectionString, testName, cancellationToken);
                try
                {
                    await RestoreDatabaseAsync(run, folder, database, target.ConnectionString, testName, replace: false, cancellationToken);
                    step($"Comprobando {testName}");
                    await SqlServerBackups.CheckAsync(target.ConnectionString, testName, cancellationToken);
                    var restored = await SqlServerBackups.ContentsAsync(target.ConnectionString, testName, cancellationToken);
                    var problems = Compare(database, restored);
                    if (problems.Count > 0)
                        throw new BackupIntegrityException($"{database.Name} no cuadra con su índice: {string.Join("; ", problems)}");
                }
                finally
                {
                    await SqlServerBackups.DropAsync(target.ConnectionString, testName, CancellationToken.None);
                }
            }

            if (manifest.Files is { } files)
            {
                step("Comprobando los ficheros");
                var tar = await DecryptAsync(folder, files.File, cancellationToken);
                var inside = await BackupFileArchive.InspectAsync(tar, cancellationToken);
                if (inside.Files != files.Count || inside.Bytes != files.Bytes)
                    throw new BackupIntegrityException($"el archivo de ficheros trae {inside.Files} ({inside.Bytes} bytes) y el índice dice {files.Count} ({files.Bytes} bytes)");
            }

            var tables = manifest.Databases.Sum(d => d.Tables.Count);
            var rows = manifest.Databases.Sum(d => d.Tables.Values.Sum());
            var summary = $"Copia del {Spanish(run.At)} restaurada y comprobada desde {store.Description}: " +
                $"{manifest.Databases.Count} {(manifest.Databases.Count == 1 ? "base" : "bases")} ({tables} tablas, {rows:N0} filas)" +
                (manifest.Files is { } f ? $" y {f.Count} ficheros" : "");
            logger.LogInformation("Prueba de restauración de {Folder} correcta", run.Folder);
            return new BackupReport(summary, warnings);
        }
        finally
        {
            TryDeleteDirectory(folder);
        }
    }

    // La restauración de verdad. Sin «as», cada base vuelve a la suya de este entorno (replace: sustituyéndola si existe; la
    // pone fuera de línea, así que la API y el servicio de vídeo pierden la conexión mientras dura); con «as», la de la app
    // se restaura con ese nombre, al lado, para mirar o sacar datos. files: también los ficheros, a sus carpetas.
    public async Task<BackupReport> RestoreAsync(BackupRun run, bool replace, string? asName, bool files, Action<string> step, CancellationToken cancellationToken)
    {
        using var _ = await gate.EnterAsync(cancellationToken);
        var warnings = new List<string>();
        var folder = Directory.CreateDirectory(targets.Work(DownloadFolder, run.Stamp)).FullName;
        try
        {
            var manifest = await FetchAsync(run, folder, step, cancellationToken);
            var restored = new List<string>();
            foreach (var database in manifest.Databases)
            {
                if (asName is not null && database.Role != BackupDatabase.App) continue;
                if (targets.Find(database.Role) is not { } target)
                {
                    warnings.Add($"{database.Name}: este entorno no tiene base de ese tipo ({database.Role}); no se restaura");
                    continue;
                }
                var name = asName ?? target.Name;
                if (!replace && await SqlServerBackups.ExistsAsync(target.ConnectionString, name, cancellationToken))
                    throw new InvalidOperationException($"La base {name} ya existe: para sustituirla, --sobrescribir.");
                step($"Restaurando {database.Name} como {name}");
                await RestoreDatabaseAsync(run, folder, database, target.ConnectionString, name, replace, cancellationToken);
                restored.Add(name);
            }

            var filesNote = "";
            if (files && manifest.Files is { } archive)
            {
                step("Devolviendo los ficheros a su sitio");
                var tar = await DecryptAsync(folder, archive.File, cancellationToken);
                var extracted = await BackupFileArchive.ExtractAsync(tar, targets.Sources, cancellationToken);
                warnings.AddRange(extracted.Skipped.Select(s => $"Fichero sin carpeta en esta configuración: {s}"));
                filesNote = $" y {extracted.Files} ficheros";
            }
            return new BackupReport($"Copia del {Spanish(run.At)} restaurada: {string.Join(", ", restored)}{filesNote}", warnings);
        }
        finally
        {
            TryDeleteDirectory(folder);
        }
    }

    // Baja del almacén el índice y los archivos de la copia y comprueba su huella y que se cifraron con la clave de esta
    // instalación.
    private async Task<BackupManifest> FetchAsync(BackupRun run, string folder, Action<string> step, CancellationToken cancellationToken)
    {
        step($"Bajando la copia {run.Folder} de {store.Description}");
        var manifestPath = Path.Combine(folder, BackupRuns.ManifestFile);
        await store.DownloadAsync(run.Key(BackupRuns.ManifestFile), manifestPath, cancellationToken);
        var manifest = await BackupManifest.ReadAsync(manifestPath, cancellationToken);

        var keyId = BackupCipher.KeyId(options.Value.Key());
        if (manifest.KeyId != keyId)
            throw new BackupIntegrityException($"la copia se cifró con otra clave (huella {manifest.KeyId}; la de esta instalación es {keyId})");

        foreach (var (file, sha256) in manifest.Databases.Select(d => (d.File, d.Sha256))
            .Concat(manifest.Files is { } files ? [(files.File, files.Sha256)] : []))
        {
            var path = Path.Combine(folder, file);
            await store.DownloadAsync(run.Key(file), path, cancellationToken);
            if (await BackupManifest.HashAsync(path, cancellationToken) != sha256)
                throw new BackupIntegrityException($"{file} no es el que se guardó (su huella SHA-256 no cuadra con el índice)");
        }
        return manifest;
    }

    private async Task RestoreDatabaseAsync(
        BackupRun run, string folder, BackupManifestDatabase database, string connectionString, string name, bool replace, CancellationToken cancellationToken)
    {
        // El .bak descifrado va a la raíz de la carpeta, donde lo lee SQL Server.
        var bak = $"{run.Stamp}-{name}.bak";
        var bakPath = targets.Work(bak);
        try
        {
            await BackupCipher.DecryptFileAsync(Path.Combine(folder, database.File), bakPath, options.Value.Key(), cancellationToken);
            await SqlServerBackups.RestoreAsync(connectionString, targets.Sql(bak), name, replace, cancellationToken);
        }
        finally
        {
            TryDelete(bakPath);
        }
    }

    private async Task<string> DecryptAsync(string folder, string file, CancellationToken cancellationToken)
    {
        var target = Path.Combine(folder, file[..^BackupRunner.Encrypted.Length]);
        await BackupCipher.DecryptFileAsync(Path.Combine(folder, file), target, options.Value.Key(), cancellationToken);
        return target;
    }

    // Lo que tiene que cumplir una base restaurada frente a su índice: las mismas tablas, la misma última migración y
    // ninguna tabla con filas que llegue vacía.
    internal static IReadOnlyList<string> Compare(BackupManifestDatabase expected, DatabaseContents restored)
    {
        var problems = new List<string>();
        if (expected.LastMigration != restored.LastMigration)
            problems.Add($"última migración {restored.LastMigration ?? "ninguna"} en vez de {expected.LastMigration ?? "ninguna"}");
        foreach (var (table, rows) in expected.Tables)
        {
            if (!restored.Tables.TryGetValue(table, out var now)) problems.Add($"falta la tabla {table}");
            else if (rows >= SignificantRows && now == 0) problems.Add($"{table} vacía (tenía {rows} filas)");
        }
        return problems;
    }

    private static string Spanish(DateTimeOffset at) =>
        Atilen.Domain.Common.SpainTime.Local(at).ToString("d MMM yyyy, H:mm", System.Globalization.CultureInfo.GetCultureInfo("es-ES"));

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

    private void TryDelete(string path)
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
}
