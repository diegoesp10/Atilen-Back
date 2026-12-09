using System.ComponentModel;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Abstractions.Videos;
using Atilen.Application.Common;
using Atilen.Application.Licensing;
using Atilen.Application.Teams;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Highlights;
using Atilen.Domain.Licensing;
using Atilen.Domain.Matches;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using Atilen.Domain.Videos;

namespace Atilen.Application.Videos;

public sealed record TeamStorageDto(
    Guid TeamId,
    string TeamName,
    string? TeamCrestUrl,
    [property: Description("Ampliaciones de este equipo (valen con la licencia contratada).")]
    int Packs,
    [property: Description("Espacio que vale ahora, en bytes: lo que incluye cada equipo más sus ampliaciones (en la prueba, lo incluido).")]
    long LimitBytes,
    [property: Description("Lo que ocupan sus vídeos (todas las temporadas), las jugadas destacadas recortadas de ellos que cubre el club y sus subidas en curso, en bytes.")]
    long UsedBytes,
    [property: Description("Lo que le queda libre, en bytes (0 si ya está lleno).")]
    long FreeBytes,
    [property: Description("true si ya no le cabe nada: hasta liberar espacio o ampliarlo, su cuerpo técnico no puede subir más vídeos.")]
    bool Full);

public sealed record ClubStorageDto(
    [property: Description("GB que incluye cada equipo, también durante la prueba. Los GB son decimales (1 GB = 1.000.000.000 bytes), como los factura Cloudflare R2.")]
    int IncludedGb,
    [property: Description("GB de cada ampliación.")]
    int PackGb,
    [property: Description("Ampliaciones que paga la licencia en el periodo en curso (las de todos los equipos).")]
    int Packs,
    [property: Description("Ampliaciones que se pagarán desde la próxima renovación si se han quitado.")]
    int? NextPacks,
    [property: Description("Espacio de todos los equipos, en bytes.")]
    long LimitBytes,
    [property: Description("Lo que ocupan los vídeos de todos los equipos, sus jugadas destacadas que cubre el club y sus subidas en curso, en bytes.")]
    long UsedBytes,
    [property: Description("Lo que queda libre entre todos, en bytes.")]
    long FreeBytes,
    [property: Description("true si algún equipo ya no tiene sitio.")]
    bool Full,
    [property: Description("El espacio de cada equipo, en el orden en que se vincularon al club: cada uno tiene el suyo.")]
    IReadOnlyList<TeamStorageDto> Teams);

public sealed record ClubStorageTeamDto(
    Guid TeamId,
    string TeamName,
    string? TeamCrestUrl,
    int Videos,
    [property: Description("Lo que ocupan los vídeos del equipo, en bytes.")]
    long SizeBytes,
    [property: Description("Lo que tienen reservado sus subidas en curso, en bytes.")]
    long UploadingBytes,
    [property: Description("Lo que ocupan las jugadas destacadas recortadas de sus vídeos que cubre el club, en bytes.")]
    long HighlightBytes = 0,
    [property: Description("Cuántos recortes de jugadas cuentan en su espacio (cada uno una vez, aunque lo tengan varias cuentas).")]
    int Highlights = 0);

public sealed record ClubStorageVideoDto(
    Guid VideoId,
    Guid MatchId,
    Guid SquadId,
    Guid TeamId,
    string TeamName,
    [property: Description("«Local vs Visitante dd-mm-aaaa».")]
    string Title,
    VideoPart Part,
    VideoStatus Status,
    [property: Description("Lo que ocupa ahora en el almacén (comprimido, si ya se ha comprimido), en bytes.")]
    long SizeBytes,
    [property: Description("Lo que ocupaba al subirlo, si se ha comprimido.")]
    long? OriginalSizeBytes,
    DateTimeOffset? KickoffAt,
    DateTimeOffset UploadedAt,
    string UploadedBy);

public sealed record ClubStorageClipDto(
    Guid ClipId,
    Guid TeamId,
    string TeamName,
    Guid VideoId,
    Guid MatchId,
    Guid SquadId,
    [property: Description("El nombre que le puso quien la guardó: el del cuerpo técnico si la tiene, si no el del primer jugador. null si solo va adjunta a notas a árbitros.")]
    string? Title,
    [property: Description("Su tipo, con el mismo criterio que Title; null si solo va adjunta a notas a árbitros.")]
    HighlightKind? Kind,
    [property: Description("«Local vs Visitante» del partido del que sale.")]
    string MatchTitle,
    DateTimeOffset? KickoffAt,
    [property: Description("Segundo del vídeo del partido en el que empieza, a la décima.")]
    decimal StartSeconds,
    decimal EndSeconds,
    decimal DurationSeconds,
    [property: Description("Lo que ocupa su archivo (un MP4 aparte del partido), en bytes: cuenta una vez aunque la tengan varias cuentas.")]
    long SizeBytes,
    [property: Description("Cuántas cuentas del cuerpo técnico la tienen en su biblioteca.")]
    int StaffCopies,
    [property: Description("Cuántos jugadores la tienen dentro de las que les cubre el club.")]
    int PlayerCopies,
    [property: Description("En cuántas notas a árbitros va adjunta.")]
    int RefereeNotes,
    [property: Description("true si ya se borró el vídeo del partido del que sale: la jugada sigue y sigue ocupando.")]
    bool VideoDeleted,
    [property: Description("Cuándo se guardó por primera vez.")]
    DateTimeOffset CreatedAt);

public sealed record ClubStorageUploadDto(
    Guid UploadId,
    Guid MatchId,
    Guid TeamId,
    string TeamName,
    VideoPart Part,
    [property: Description("Lo que ocupará al terminar: cuenta ya en el espacio de su equipo.")]
    long SizeBytes,
    long ReceivedBytes,
    DateTimeOffset ExpiresAt,
    string UploadedBy);

public sealed record ClubStorageReportDto(
    ClubStorageDto Summary,
    [property: Description("Lo que ocupa cada equipo del club, del que más al que menos.")]
    IReadOnlyList<ClubStorageTeamDto> Teams,
    [property: Description("Cada vídeo del club, del que más ocupa al que menos.")]
    IReadOnlyList<ClubStorageVideoDto> Videos,
    [property: Description("Subidas sin terminar: su tamaño ya está reservado.")]
    IReadOnlyList<ClubStorageUploadDto> Uploads,
    [property: Description("Cada recorte de jugada que cuenta en el espacio de su equipo, del que más ocupa al que menos. Se ven con POST /media/clubs/me/storage/clips/{clipId}/ticket.")]
    IReadOnlyList<ClubStorageClipDto> Clips,
    [property: Description("Recortes de jugadas destacadas de los vídeos del club que cubre el club (los tiene alguien de su cuerpo técnico o un jugador dentro de las que le cubre): cuántos hay. Los que solo cubre la licencia de un jugador, o de quien ya dejó el club, no cuentan.")]
    int Highlights = 0,
    [property: Description("Lo que ocupan esos recortes, en bytes: cuentan en el espacio del equipo aunque se borre el vídeo del que salen.")]
    long HighlightBytes = 0);

public sealed record ClubStorageCheckTeamDto(
    Guid TeamId,
    string TeamName,
    [property: Description("Lo que dice la app que ocupan sus vídeos.")]
    long ExpectedBytes,
    [property: Description("Lo que ocupan sus archivos en Cloudflare R2.")]
    long StoredBytes);

public sealed record ClubStorageCheckIssueDto(
    Guid VideoId,
    string Title,
    string TeamName,
    long ExpectedBytes,
    [property: Description("Lo que mide el archivo en el almacén; null si no está.")]
    long? StoredBytes);

public sealed record ClubStorageCheckDto(
    [property: Description("Dónde se guardan los vídeos (r2 = Cloudflare R2).")]
    string Provider,
    int Videos,
    [property: Description("Vídeos cuyo archivo está en el almacén y mide lo mismo que dice la app.")]
    int Matching,
    [property: Description("Lo que ocupan en el almacén los archivos de los vídeos del club.")]
    long StoredBytes,
    IReadOnlyList<ClubStorageCheckTeamDto> Teams,
    [property: Description("Vídeos cuyo archivo no está en el almacén.")]
    IReadOnlyList<ClubStorageCheckIssueDto> Missing,
    [property: Description("Vídeos cuyo archivo mide distinto de lo que dice la app.")]
    IReadOnlyList<ClubStorageCheckIssueDto> SizeMismatch,
    [property: Description("Archivos de la carpeta del club que no son de ningún vídeo (restos de más de un día): no cuentan en su espacio y los revisa el administrador.")]
    int ExtraFiles,
    long ExtraBytes,
    DateTimeOffset CheckedAt);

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
        var team = (await teams.GetByIdsAsync([teamId], cancellationToken)).FirstOrDefault();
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

// El club de un vídeo que se acaba de aceptar y el espacio de su equipo contando ya ese vídeo: con eso, quien lo guarda
// pone al día los avisos de espacio en el mismo guardado.
internal sealed record ClubVideoRoom(Club Club, TeamStorageDto SpaceAfter);

internal static class ClubVideoSpaceGuard
{
    // Antes de aceptar un vídeo de una plantilla: su equipo, con la licencia del club, tiene que tener sitio. Si no lo tiene,
    // se avisa al club (es quien puede ampliarlo, aunque suba su cuerpo técnico) antes de rechazarlo.
    public static async Task<ClubVideoRoom> EnsureRoomAsync(
        Squad squad, long sizeBytes, IClubStore clubs, ILicenseGate gate, ClubVideoSpace space, VideoStorageAlerts storageAlerts,
        IUnitOfWork unitOfWork, CancellationToken cancellationToken)
    {
        var club = await clubs.GetByTeamAsync(squad.TeamId, cancellationToken)
            ?? throw new ConflictException(ErrorCode.VideoClubRequired);
        return await EnsureRoomAsync(club, squad.TeamId, sizeBytes, gate, space, storageAlerts, unitOfWork, cancellationToken);
    }

    public static async Task<ClubVideoRoom> EnsureRoomAsync(
        Club club, Guid teamId, long sizeBytes, ILicenseGate gate, ClubVideoSpace space, VideoStorageAlerts storageAlerts, IUnitOfWork unitOfWork,
        CancellationToken cancellationToken)
    {
        var license = await gate.EnsureForClubAsync(club, cancellationToken);
        var team = await space.DescribeTeamAsync(club, license, teamId, cancellationToken);
        if (sizeBytes > team.FreeBytes)
        {
            await storageAlerts.RefusedAsync(club, team, sizeBytes, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            throw ClubVideoSpace.Full(sizeBytes, team);
        }
        return new ClubVideoRoom(club, ClubVideoSpace.With(team, sizeBytes));
    }
}

// El espacio del equipo de una plantilla, para el cuerpo técnico que va a subir un vídeo.
public sealed record GetSquadVideoSpaceQuery(Guid SquadId) : IQuery<TeamStorageDto>;

internal sealed class GetSquadVideoSpaceHandler(
    ICurrentUser currentUser,
    ISquadStore squads,
    IClubStore clubs,
    ILicenseGate gate,
    ClubVideoSpace space,
    TimeProvider clock) : IQueryHandler<GetSquadVideoSpaceQuery, TeamStorageDto>
{
    public async Task<TeamStorageDto> Handle(GetSquadVideoSpaceQuery query, CancellationToken cancellationToken)
    {
        var squad = await Resolvers.SquadForStaffAsync(squads, currentUser, clubs, query.SquadId, clock, cancellationToken);
        var club = await clubs.GetByTeamAsync(squad.TeamId, cancellationToken)
            ?? throw new ConflictException(ErrorCode.VideoClubRequired);
        return await space.DescribeTeamAsync(club, await gate.EnsureForClubAsync(club, cancellationToken), squad.TeamId, cancellationToken);
    }
}

// El espacio de los equipos del club con el detalle: cada equipo, cada vídeo, cada recorte de jugada que cuenta y las subidas
// en curso. Solo la cuenta del club.
public sealed record GetClubStorageQuery : IQuery<ClubStorageReportDto>;

internal sealed class GetClubStorageHandler(
    ICurrentUser currentUser,
    IClubStore clubs,
    ILicenseGate gate,
    ITeamStore teams,
    IMatchStore matches,
    ICoachStore coaches,
    IMatchVideoStore videos,
    IVideoUploadStore uploads,
    IHighlightClipStore clips,
    ILicensingCatalog catalog,
    TimeProvider clock) : IQueryHandler<GetClubStorageQuery, ClubStorageReportDto>
{
    public async Task<ClubStorageReportDto> Handle(GetClubStorageQuery query, CancellationToken cancellationToken)
    {
        var club = await Resolvers.CurrentClubAsync(currentUser, clubs, cancellationToken);
        var license = await gate.EnsureForClubAsync(club, cancellationToken);
        var teamIds = ClubVideoSpace.TeamIds(club);

        var list = await videos.GetByTeamsAsync(teamIds, cancellationToken);
        var open = await uploads.GetOpenByTeamsAsync(teamIds, clock.GetUtcNow(), cancellationToken);
        var counted = await clips.GetCountedByTeamsAsync(teamIds, cancellationToken);
        var highlightBytes = counted.GroupBy(c => c.Clip.TeamId).ToDictionary(g => g.Key, g => g.Sum(c => c.Clip.SizeBytes));
        var teamMap = (await teams.GetByIdsAsync(teamIds, cancellationToken)).ToDictionary(t => t.Id);
        var matchIds = list.Select(v => v.MatchId).Concat(counted.Select(c => c.Clip.MatchId)).Distinct().ToList();
        var matchMap = matchIds.Count == 0
            ? new Dictionary<Guid, Match>()
            : (await matches.GetByIdsAsync(matchIds, cancellationToken)).ToDictionary(m => m.Id);
        // Los rivales de los partidos de las jugadas, para su «Local vs Visitante».
        var rivalIds = counted
            .Select(c => matchMap.GetValueOrDefault(c.Clip.MatchId))
            .OfType<Match>()
            .SelectMany(m => new[] { m.HomeTeamId, m.AwayTeamId })
            .Where(id => !teamMap.ContainsKey(id))
            .Distinct()
            .ToList();
        var rivalNames = rivalIds.Count == 0
            ? new Dictionary<Guid, string>()
            : (await teams.GetByIdsAsync(rivalIds, cancellationToken)).ToDictionary(t => t.Id, t => t.Name);
        var coachIds = list.Select(v => v.UploadedByCoachId).Concat(open.Select(u => u.Session.CoachId)).OfType<Guid>().Distinct().ToList();
        var coachNames = coachIds.Count == 0
            ? new Dictionary<Guid, string>()
            : (await coaches.GetByIdsAsync(coachIds, cancellationToken)).ToDictionary(c => c.Id, c => c.DisplayName);

        string TeamName(Guid id) => teamMap.TryGetValue(id, out var team) ? team.Name : rivalNames.GetValueOrDefault(id) ?? "Equipo";
        string Uploader(Guid? coachId) => coachId is { } id && coachNames.TryGetValue(id, out var name) ? name : club.Name;
        DateTimeOffset? Kickoff(Guid matchId) => matchMap.TryGetValue(matchId, out var match) ? match.KickoffAt : null;

        var videoRows = list
            .OrderByDescending(v => v.SizeBytes).ThenByDescending(v => v.UploadedAt)
            .Select(v => new ClubStorageVideoDto(
                v.Id, v.MatchId, v.SquadId, v.TeamId, TeamName(v.TeamId), v.Title, v.Part, v.Status, v.SizeBytes, v.OriginalSizeBytes,
                Kickoff(v.MatchId), v.UploadedAt, Uploader(v.UploadedByCoachId)))
            .ToList();
        var liveVideos = list.Select(v => v.Id).ToHashSet();
        var clipRows = counted
            .OrderByDescending(c => c.Clip.SizeBytes).ThenByDescending(c => c.Clip.CreatedAt)
            .Select(c =>
            {
                var (clip, named) = (c.Clip, c.Holders.FirstOrDefault());
                var match = matchMap.GetValueOrDefault(clip.MatchId);
                return new ClubStorageClipDto(
                    clip.Id, clip.TeamId, TeamName(clip.TeamId), clip.VideoId, clip.MatchId, clip.SquadId, named?.Title, named?.Kind,
                    match is null ? "Partido" : $"{TeamName(match.HomeTeamId)} vs {TeamName(match.AwayTeamId)}", match?.KickoffAt,
                    clip.StartSeconds, clip.EndSeconds, clip.DurationSeconds, clip.SizeBytes,
                    c.Holders.Count(h => h.OfStaff), c.Holders.Count(h => !h.OfStaff), c.RefereeNotes, !liveVideos.Contains(clip.VideoId), clip.CreatedAt);
            })
            .ToList();
        var uploadRows = open
            .OrderBy(u => u.Session.CreatedAt)
            .Select(u => new ClubStorageUploadDto(
                u.Session.Id, u.Session.MatchId, u.TeamId, TeamName(u.TeamId), u.Session.Part, u.Session.SizeBytes, u.Session.ReceivedBytes,
                u.Session.ExpiresAt, Uploader(u.Session.CoachId)))
            .ToList();
        var teamRows = teamIds
            .Select(id => new ClubStorageTeamDto(
                id, TeamName(id), teamMap.TryGetValue(id, out var team) ? team.CrestLink() : null,
                list.Count(v => v.TeamId == id), list.Where(v => v.TeamId == id).Sum(v => v.SizeBytes),
                open.Where(u => u.TeamId == id).Sum(u => u.Session.SizeBytes), highlightBytes.GetValueOrDefault(id), counted.Count(c => c.Clip.TeamId == id)))
            .OrderByDescending(t => t.SizeBytes + t.UploadingBytes + t.HighlightBytes).ThenBy(t => t.TeamName, StringComparer.CurrentCulture)
            .ToList();

        var usedByTeam = teamIds.ToDictionary(
            id => id,
            id => list.Where(v => v.TeamId == id).Sum(v => v.SizeBytes) + highlightBytes.GetValueOrDefault(id) + open.Where(u => u.TeamId == id).Sum(u => u.Session.SizeBytes));
        var summary = ClubVideoSpace.Summary(license, await catalog.GetAsync(cancellationToken), club.Teams, teamMap, usedByTeam);
        return new ClubStorageReportDto(summary, teamRows, videoRows, uploadRows, clipRows, clipRows.Count, highlightBytes.Values.Sum());
    }
}

// Comprueba con el almacén (Cloudflare R2) lo que ocupa de verdad cada equipo del club: lista la carpeta de sus vídeos y
// la cruza con la base. Solo la cuenta del club; no enseña las claves del almacén.
public sealed record CheckClubStorageCommand : ICommand<ClubStorageCheckDto>;

internal sealed class CheckClubStorageHandler(
    ICurrentUser currentUser,
    IClubStore clubs,
    ITeamStore teams,
    IMatchVideoStore videos,
    IVideoUploadStore uploads,
    IHighlightClipStore clips,
    IVideoStorage storage,
    TimeProvider clock) : ICommandHandler<CheckClubStorageCommand, ClubStorageCheckDto>
{
    public async Task<ClubStorageCheckDto> Handle(CheckClubStorageCommand command, CancellationToken cancellationToken)
    {
        var club = await Resolvers.CurrentClubAsync(currentUser, clubs, cancellationToken);
        var teamIds = ClubVideoSpace.TeamIds(club);
        var list = await videos.GetByTeamsAsync(teamIds, cancellationToken);
        var teamMap = (await teams.GetByIdsAsync(teamIds, cancellationToken)).ToDictionary(t => t.Id);
        string TeamName(Guid id) => teamMap.TryGetValue(id, out var team) ? team.Name : "Equipo";

        // Las carpetas donde están los archivos de sus vídeos (una por club; más si cambió de nombre).
        var folders = list
            .Select(v => v.StorageKey.LastIndexOf('/') is var slash and > 0 ? v.StorageKey[..slash] : null)
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var files = new Dictionary<string, StoredVideoObject>(StringComparer.Ordinal);
        foreach (var folder in folders)
            await foreach (var file in storage.ListFolderAsync(folder, cancellationToken))
                files[file.Key] = file;

        var known = await AdminVideoStorage.KnownKeysAsync(list, uploads, clips, cancellationToken);
        var now = clock.GetUtcNow();
        var missing = new List<ClubStorageCheckIssueDto>();
        var mismatch = new List<ClubStorageCheckIssueDto>();
        var storedByTeam = new Dictionary<Guid, long>();
        foreach (var video in list.OrderByDescending(v => v.UploadedAt))
        {
            if (!files.TryGetValue(video.StorageKey, out var file))
            {
                missing.Add(new ClubStorageCheckIssueDto(video.Id, video.Title, TeamName(video.TeamId), video.SizeBytes, null));
                continue;
            }
            storedByTeam[video.TeamId] = storedByTeam.GetValueOrDefault(video.TeamId) + file.SizeBytes;
            if (file.SizeBytes != video.SizeBytes)
                mismatch.Add(new ClubStorageCheckIssueDto(video.Id, video.Title, TeamName(video.TeamId), video.SizeBytes, file.SizeBytes));
        }
        var extras = files.Values.Where(f => !known.Contains(f.Key) && AdminVideoStorage.OldEnough(f, now)).ToList();

        var teamRows = teamIds
            .Select(id => new ClubStorageCheckTeamDto(id, TeamName(id), list.Where(v => v.TeamId == id).Sum(v => v.SizeBytes), storedByTeam.GetValueOrDefault(id)))
            .OrderByDescending(t => t.StoredBytes).ThenBy(t => t.TeamName, StringComparer.CurrentCulture)
            .ToList();
        return new ClubStorageCheckDto(
            storage.Info.Provider, list.Count, list.Count - missing.Count - mismatch.Count, storedByTeam.Values.Sum(), teamRows, missing, mismatch,
            extras.Count, extras.Sum(f => f.SizeBytes), now);
    }
}
