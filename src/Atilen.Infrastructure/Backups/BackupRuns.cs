using System.Globalization;
using Atilen.Domain.Common;

namespace Atilen.Infrastructure.Backups;

internal enum BackupTier
{
    Recent,
    Weekly,
    Monthly,
}

// Cuánto se guarda cada copia, sin guardar ninguna dos veces: la primera de cada mes (en hora de España) es mensual y se
// guarda 13 meses; si no, la primera de cada semana es semanal y se guarda 8 semanas; el resto, 7 días. Cada clase va en su
// carpeta para que las reglas del bucket (infra/r2/atilen-copias.lifecycle.json, que tiene que decir lo mismo) las borren.
internal static class BackupRetention
{
    public static string Folder(BackupTier tier) => tier switch
    {
        BackupTier.Monthly => "mensuales",
        BackupTier.Weekly => "semanales",
        _ => "recientes",
    };

    public static TimeSpan Keep(BackupTier tier) => tier switch
    {
        BackupTier.Monthly => TimeSpan.FromDays(400),
        BackupTier.Weekly => TimeSpan.FromDays(56),
        _ => TimeSpan.FromDays(7),
    };

    public static BackupTier? TierOf(string folder) =>
        Enum.GetValues<BackupTier>().Cast<BackupTier?>().FirstOrDefault(tier => Folder(tier!.Value) == folder);

    public static BackupTier Classify(DateTimeOffset now, IEnumerable<BackupRun> existing)
    {
        var local = SpainTime.Local(now).DateTime;
        var previous = existing.Select(run => (run.Tier, At: SpainTime.Local(run.At).DateTime)).ToList();
        if (!previous.Any(run => run.Tier == BackupTier.Monthly && run.At.Year == local.Year && run.At.Month == local.Month))
            return BackupTier.Monthly;
        if (!previous.Any(run => run.Tier != BackupTier.Recent && SameWeek(run.At, local)))
            return BackupTier.Weekly;
        return BackupTier.Recent;
    }

    private static bool SameWeek(DateTime a, DateTime b) =>
        ISOWeek.GetYear(a) == ISOWeek.GetYear(b) && ISOWeek.GetWeekOfYear(a) == ISOWeek.GetWeekOfYear(b);
}

// Una copia guardada: su clase, el entorno que la hizo y cuándo. Todo lo suyo va en la carpeta
// «<clase>/<entorno>/<fecha en UTC>/», con el índice (manifiesto.json) como último archivo: sin él, no terminó.
internal sealed record BackupRun(BackupTier Tier, string Environment, string Stamp, DateTimeOffset At)
{
    public string Folder => $"{BackupRetention.Folder(Tier)}/{Environment}/{Stamp}";

    public string Key(string file) => $"{Folder}/{file}";

    public static BackupRun Create(BackupTier tier, string environment, DateTimeOffset at) =>
        new(tier, environment, BackupRuns.Stamp(at), at);
}

internal static class BackupRuns
{
    public const string ManifestFile = "manifiesto.json";

    private const string StampFormat = "yyyy-MM-dd_HHmmss'Z'";

    public static string Stamp(DateTimeOffset at) => at.UtcDateTime.ToString(StampFormat, CultureInfo.InvariantCulture);

    public static string EnvironmentSegment(string environmentName) => environmentName.Trim().ToLowerInvariant();

    // Las copias de una lista de claves del almacén: solo las terminadas (con su índice) o, para borrar las caducadas,
    // también las que se quedaron a medias.
    public static IReadOnlyList<BackupRun> Parse(IEnumerable<string> keys, bool completeOnly = true) =>
        [.. keys
            .Select(key => key.Split('/'))
            .Where(parts => parts.Length == 4 && (!completeOnly || parts[3] == ManifestFile))
            .Select(parts => (Tier: BackupRetention.TierOf(parts[0]), Environment: parts[1], Stamp: parts[2]))
            .Where(run => run.Tier is not null)
            .Select(run => DateTime.TryParseExact(run.Stamp, StampFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var at)
                    ? new BackupRun(run.Tier!.Value, run.Environment, run.Stamp, new DateTimeOffset(at, TimeSpan.Zero))
                    : null)
            .OfType<BackupRun>()
            .Distinct()
            .OrderBy(run => run.At)];

    // Todas las copias terminadas de un entorno, de la más antigua a la más reciente.
    public static async Task<IReadOnlyList<BackupRun>> ListAsync(IBackupStore store, string environment, CancellationToken cancellationToken)
    {
        var runs = new List<BackupRun>();
        foreach (var tier in Enum.GetValues<BackupTier>())
            runs.AddRange(Parse(await store.ListAsync($"{BackupRetention.Folder(tier)}/{environment}/", cancellationToken)));
        return [.. runs.OrderBy(run => run.At)];
    }
}
