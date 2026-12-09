using Atilen.Domain.Alerts;
using Atilen.Domain.Clubs;
using Atilen.Domain.Licensing;

namespace Atilen.Application.Videos;

// Avisos del espacio de vídeo de cada equipo en la campanita del club, que es quien puede ampliarlo: al pasar del 80 % y del
// 95 % de lo que tiene el equipo, y cuando un vídeo no le cabe. Del uso de cada equipo solo queda abierto el del nivel de
// ahora con el espacio de ahora: al subir de nivel, bajar (se borran vídeos, se comprime uno, caduca una subida) o cambiar
// su espacio, el anterior se da por resuelto. El de un vídeo que no cabe sigue hasta que cambia el espacio del equipo. El
// mismo aviso no vuelve en una semana, para que una subida que se empieza y se abandona cerca del límite no llene la
// campanita. Los de equipos que ya no son del club (y los de antes del espacio por equipo) se resuelven al repasar el club.
internal sealed class VideoStorageAlerts(IAlertStore alerts, ClubVideoSpace space, IClubStore clubs, ILicenseStore licenses, TimeProvider clock)
{
    public const string KeyPrefix = "video-storage:";
    public const string Link = "/club/espacio";

    // Del más alto al más bajo: el nivel es el primero que se alcanza.
    public static readonly IReadOnlyList<int> LevelsPercent = [95, 80];
    public static readonly TimeSpan Quiet = TimeSpan.FromDays(7);

    // Todos los equipos del club, con el espacio que tienen ahora.
    public async Task<VideoStorageAlertsSynced> SyncAsync(Club club, AccountLicense license, CancellationToken cancellationToken)
    {
        var summary = await space.DescribeAsync(club, license, cancellationToken);
        var mine = await StorageAlertsAsync(club, cancellationToken);
        var now = clock.GetUtcNow();

        var prefixes = summary.Teams.Select(t => TeamPrefix(t.TeamId)).ToList();
        var resolved = 0;
        foreach (var alert in mine.Where(a => !a.IsResolved && !prefixes.Any(p => a.Key.StartsWith(p, StringComparison.Ordinal))))
        {
            alert.Resolve(now);
            resolved++;
        }

        var raised = 0;
        foreach (var team in summary.Teams)
        {
            var synced = Sync(club, team, mine, null, now);
            raised += synced.Raised;
            resolved += synced.Resolved;
        }
        return new VideoStorageAlertsSynced(raised, resolved);
    }

    public async Task<VideoStorageAlertsSynced> SyncAsync(Club club, TeamStorageDto team, CancellationToken cancellationToken) =>
        Sync(club, team, await StorageAlertsAsync(club, cancellationToken), null, clock.GetUtcNow());

    // Tras borrar un vídeo de un equipo: puede haber bajado de nivel. Sin club o sin licencia no hay espacio que vigilar (y
    // borrar no debe fallar por eso).
    public async Task<VideoStorageAlertsSynced> SyncTeamAsync(Guid teamId, CancellationToken cancellationToken)
    {
        if (await clubs.GetByTeamAsync(teamId, cancellationToken) is not { } club
            || await licenses.GetByClubAsync(club.Id, cancellationToken) is not { } license)
            return new VideoStorageAlertsSynced(0, 0);
        return await SyncAsync(club, await space.DescribeTeamAsync(club, license, teamId, cancellationToken), cancellationToken);
    }

    // Un vídeo que no cabe: el club tiene que saberlo aunque el espacio del equipo no haya cambiado de nivel.
    public async Task<VideoStorageAlertsSynced> RefusedAsync(Club club, TeamStorageDto team, long sizeBytes, CancellationToken cancellationToken) =>
        Sync(club, team, await StorageAlertsAsync(club, cancellationToken), sizeBytes, clock.GetUtcNow());

    public static int Level(long usedBytes, long limitBytes)
    {
        if (limitBytes <= 0) return usedBytes > 0 ? LevelsPercent[0] : 0;
        var percent = (decimal)usedBytes * 100 / limitBytes;
        return LevelsPercent.FirstOrDefault(level => percent >= level);
    }

    public static string TeamPrefix(Guid teamId) => $"{KeyPrefix}{teamId:N}:";

    public static string TeamLink(Guid teamId) => $"{Link}?equipo={teamId}";

    private async Task<List<Alert>> StorageAlertsAsync(Club club, CancellationToken cancellationToken) =>
        (await alerts.GetForAsync(club.Id, null, null, cancellationToken)).Where(a => a.Kind == AlertKind.VideoStorageLow).ToList();

    private VideoStorageAlertsSynced Sync(Club club, TeamStorageDto team, IReadOnlyList<Alert> clubAlerts, long? refusedBytes, DateTimeOffset now)
    {
        var prefix = TeamPrefix(team.TeamId);
        var mine = clubAlerts.Where(a => a.Key.StartsWith(prefix, StringComparison.Ordinal)).ToList();
        var limitGb = team.LimitBytes / StorageUnits.BytesPerGb;
        var level = Level(team.UsedBytes, team.LimitBytes);
        var usageKey = level > 0 ? $"{prefix}{level}:{limitGb}" : null;
        var refusedPrefix = $"{prefix}full:{limitGb}:";

        var resolved = 0;
        foreach (var alert in mine.Where(a => !a.IsResolved && a.Key != usageKey && !a.Key.StartsWith(refusedPrefix, StringComparison.Ordinal)))
        {
            alert.Resolve(now);
            resolved++;
        }

        var raised = 0;
        if (refusedBytes is { } size)
        {
            var key = $"{refusedPrefix}{DateOnly.FromDateTime(now.UtcDateTime):yyyy-MM-dd}";
            if (!mine.Any(a => a.Key == key))
            {
                alerts.Add(Alert.ForClub(club.Id, AlertKind.VideoStorageLow, key, $"Un vídeo no ha cabido en el espacio de {team.TeamName}",
                    $"Se ha intentado subir un vídeo de {StorageUnits.Text(size)} y a {team.TeamName} le quedan {StorageUnits.Text(team.FreeBytes)} libres " +
                    $"de {StorageUnits.Text(team.LimitBytes)}. Hasta que amplíes su espacio o se borren vídeos de ese equipo que ya no necesitéis, no se podrá subir.",
                    TeamLink(team.TeamId), null, now));
                raised++;
            }
        }

        // Con un vídeo que no ha cabido ya avisado, el del nivel sobra: su mensaje dice lo mismo.
        var refusedOpen = refusedBytes is not null || mine.Any(a => !a.IsResolved && a.Key.StartsWith(refusedPrefix, StringComparison.Ordinal));
        if (usageKey is not null && !refusedOpen && !mine.Any(a => a.Key == usageKey && (!a.IsResolved || now - a.CreatedAt < Quiet)))
        {
            var percent = (int)Math.Floor((decimal)team.UsedBytes * 100 / Math.Max(1, team.LimitBytes));
            alerts.Add(Alert.ForClub(club.Id, AlertKind.VideoStorageLow, usageKey,
                level >= LevelsPercent[0] ? $"El espacio de vídeo de {team.TeamName} está casi lleno" : $"Queda poco espacio de vídeo en {team.TeamName}",
                $"Los vídeos de {team.TeamName} ocupan {StorageUnits.Text(team.UsedBytes)} de {StorageUnits.Text(team.LimitBytes)} ({percent} %): " +
                $"quedan {StorageUnits.Text(team.FreeBytes)} libres. Amplía su espacio o pide a su cuerpo técnico que borre los vídeos que ya " +
                "no necesitéis, para poder seguir subiendo partidos.",
                TeamLink(team.TeamId), null, now));
            raised++;
        }

        return new VideoStorageAlertsSynced(raised, resolved);
    }
}

internal sealed record VideoStorageAlertsSynced(int Raised, int Resolved);
