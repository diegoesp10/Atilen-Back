using Atilen.Application.Common;
using Atilen.Application.Licensing;
using Atilen.Application.Teams;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Highlights;
using Atilen.Domain.Licensing;
using Atilen.Domain.Teams;
using Atilen.Domain.Videos;

namespace Atilen.Application.Videos;

// Espacio de vídeo de cada equipo de un club: lo que incluye cada equipo más sus ampliaciones, y lo que ocupan sus vídeos
// (todas las temporadas) y las jugadas destacadas recortadas de ellos que cubre el club, más lo que reservan sus subidas
// abiertas. La app es la única que escribe en el almacén, así que la cuenta sale de la base; la comprobación con R2 está
// aparte (CheckClubStorageHandler).
internal sealed class ClubVideoSpace(
    IMatchVideoStore videos, IVideoUploadStore uploads, IHighlightClipStore clips, ITeamStore teams, ILicensingCatalog catalog, TimeProvider clock)
{
    // Lo que ocupa cada uno de esos equipos: sus vídeos, las jugadas recortadas de ellos que cubre el club y sus subidas
    // abiertas.
    public async Task<IReadOnlyDictionary<Guid, long>> UsedBytesByTeamAsync(IReadOnlyCollection<Guid> teamIds, CancellationToken cancellationToken)
    {
        if (teamIds.Count == 0) return new Dictionary<Guid, long>();
        var stored = await videos.SizeByTeamAsync(teamIds, cancellationToken);
        var highlights = await clips.SizeByTeamAsync(teamIds, cancellationToken);
        var reserved = await uploads.GetOpenByTeamsAsync(teamIds, clock.GetUtcNow(), cancellationToken);
        return teamIds.Distinct().ToDictionary(
            id => id,
            id => stored.GetValueOrDefault(id) + highlights.GetValueOrDefault(id) + reserved.Where(u => u.TeamId == id).Sum(u => u.Session.SizeBytes));
    }

    public async Task<ClubStorageDto> DescribeAsync(Club club, AccountLicense license, CancellationToken cancellationToken)
    {
        var teamIds = TeamIds(club);
        var teamMap = (await teams.GetByIdsAsync(teamIds, cancellationToken)).ToDictionary(t => t.Id);
        return Summary(license, await catalog.GetAsync(cancellationToken), club.Teams, teamMap, await UsedBytesByTeamAsync(teamIds, cancellationToken));
    }

    // El espacio de algunos equipos del club (los de un técnico), sin el resto.
    public async Task<IReadOnlyList<TeamStorageDto>> DescribeTeamsAsync(
        Club club, AccountLicense license, IReadOnlyCollection<Guid> teamIds, CancellationToken cancellationToken)
    {
        var clubTeams = club.Teams.Where(t => teamIds.Contains(t.TeamId)).ToList();
        var ids = clubTeams.Select(t => t.TeamId).ToList();
        var teamMap = (await teams.GetByIdsAsync(ids, cancellationToken)).ToDictionary(t => t.Id);
        return Summary(license, await catalog.GetAsync(cancellationToken), clubTeams, teamMap, await UsedBytesByTeamAsync(ids, cancellationToken)).Teams;
    }

    public async Task<TeamStorageDto> DescribeTeamAsync(Club club, AccountLicense license, Guid teamId, CancellationToken cancellationToken)
    {
        var clubTeam = club.Team(teamId);
        var used = (await UsedBytesByTeamAsync([teamId], cancellationToken)).GetValueOrDefault(teamId);
        var team = await teams.GetByIdsAsync([teamId], cancellationToken) is [var found, ..] ? found : null;
        return ForTeam(license, await catalog.GetAsync(cancellationToken), clubTeam, team, used);
    }

    // El espacio de esos equipos del club (todos, o los de un técnico) y el total entre ellos.
    public static ClubStorageDto Summary(
        AccountLicense license, LicensingSettings settings, IEnumerable<ClubTeam> clubTeams, IReadOnlyDictionary<Guid, Team> teamMap,
        IReadOnlyDictionary<Guid, long> usedByTeam)
    {
        var rows = clubTeams
            .OrderBy(t => t.AddedAt)
            .Select(t => ForTeam(license, settings, t, teamMap.GetValueOrDefault(t.TeamId), usedByTeam.GetValueOrDefault(t.TeamId)))
            .ToList();
        var limit = rows.Sum(t => t.LimitBytes);
        var used = rows.Sum(t => t.UsedBytes);
        return new ClubStorageDto(
            settings.IncludedStorageGb, settings.StoragePackGb, license.StoragePacks, license.NextStoragePacks,
            limit, used, Math.Max(0, limit - used), rows.Any(t => t.Full), rows);
    }

    public static TeamStorageDto ForTeam(AccountLicense license, LicensingSettings settings, ClubTeam clubTeam, Team? team, long usedBytes)
    {
        var limit = license.TeamStorageLimitBytes(settings.IncludedStorageGb, settings.StoragePackGb, clubTeam.StoragePacks);
        return new TeamStorageDto(
            clubTeam.TeamId, team?.Name ?? "Equipo", team?.CrestLink(), clubTeam.StoragePacks, limit, usedBytes,
            Math.Max(0, limit - usedBytes), usedBytes >= limit);
    }

    public static ConflictException Full(long sizeBytes, TeamStorageDto space) =>
        new(ErrorCode.VideoClubStorageFull, StorageUnits.Text(sizeBytes), space.TeamName,
            $"{StorageUnits.Text(space.FreeBytes)} libres de {StorageUnits.Text(space.LimitBytes)}");

    // El espacio del equipo contando ya un vídeo que se acaba de aceptar (su subida reserva su tamaño desde que empieza).
    public static TeamStorageDto With(TeamStorageDto space, long addedBytes)
    {
        var used = space.UsedBytes + addedBytes;
        return space with { UsedBytes = used, FreeBytes = Math.Max(0, space.LimitBytes - used), Full = used >= space.LimitBytes };
    }

    // Quitar ampliaciones a un equipo: lo que ya ocupa tiene que caber en lo que le quedaría.
    public async Task EnsureTeamFitsAsync(
        Club club, AccountLicense license, LicensingSettings settings, Guid teamId, int storagePacks, CancellationToken cancellationToken)
    {
        var space = await DescribeTeamAsync(club, license, teamId, cancellationToken);
        var limit = license.TeamStorageLimitBytes(settings.IncludedStorageGb, settings.StoragePackGb, storagePacks);
        if (space.UsedBytes > limit)
            throw new ConflictException(ErrorCode.LicenseStorageTooSmall, space.TeamName, StorageUnits.Text(space.UsedBytes), StorageUnits.Text(limit));
    }

    public static IReadOnlyCollection<Guid> TeamIds(Club club) => club.Teams.Select(t => t.TeamId).Distinct().ToList();
}
