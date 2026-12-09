using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Videos;
using Atilen.Application.Common;
using Atilen.Application.OfficialSheets;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Matches;
using Atilen.Domain.OfficialSheets;
using Atilen.Domain.Squads;
using Atilen.Domain.Videos;
using Microsoft.Extensions.Options;

namespace Atilen.Application.Videos.Analysis;

// Quién ve la propuesta del vídeo: el cuerpo técnico vigente, que es quien escribe el acta interna, y el club propietario
// y el administrador, que solo la consultan.
internal sealed class VideoAnalysisReader(
    ICurrentUser currentUser,
    ISquadStore squads,
    IClubStore clubs,
    IMatchStore matches,
    IMatchVideoStore videos,
    IMatchVideoAnalysisStore analyses,
    IVideoAnalyzerHeartbeatStore analyzers,
    IOfficialSheetStore sheets,
    IOptions<VideoAnalysisOptions> options,
    TimeProvider clock)
{
    public bool Enabled => options.Value.Enabled;

    public async Task<VideoAnalysisScope> ScopeAsync(Guid squadId, Guid matchId, bool managersOnly, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated) throw new UnauthenticatedException();

        var squad = await squads.GetByIdAsync(squadId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.SquadNotFound, squadId);
        // Pedir, repetir o volcar el análisis es del cuerpo técnico; el club y el administrador lo consultan.
        var manager = SquadAccess.IsStaff(squad, currentUser, clock);
        if (managersOnly && !manager)
            throw new ForbiddenException(await SquadAccess.IsClubOfAsync(squad, currentUser, clubs, cancellationToken)
                ? ErrorCode.SquadClubReadOnly
                : ErrorCode.SquadStaffOnly);
        if (!manager && !currentUser.IsAdmin && !await SquadAccess.IsManagerAsync(squad, currentUser, clock, clubs, cancellationToken))
            throw new ForbiddenException(ErrorCode.SquadManagersOnly);

        var match = await matches.GetByIdAsync(matchId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.MatchNotFound, matchId);
        if (match.SeasonId != squad.SeasonId || !match.Involves(squad.TeamId))
            throw new ConflictException(ErrorCode.MatchNotOfSquad);

        var ours = (await videos.GetByMatchAsync(match.Id, cancellationToken))
            .Where(v => v.SquadId == squad.Id && !v.IsDeleted)
            .OrderBy(v => v.Part)
            .ToList();
        var byVideo = (await analyses.GetByVideosAsync(ours.Select(v => v.Id), cancellationToken)).ToDictionary(a => a.VideoId);

        return new VideoAnalysisScope(squad, match, manager, ours, byVideo);
    }

    public async Task<MatchVideoAnalysisDto> BuildAsync(VideoAnalysisScope scope, CancellationToken cancellationToken)
    {
        var parts = new List<VideoAnalysisPartDto>();
        var sheet = await sheets.GetByMatchAsync(scope.Match.Id, cancellationToken);
        var hints = scope.Analyses.Values.Any(a => a.Status == VideoAnalysisStatus.Ready) ? Hints(scope, sheet) : null;
        foreach (var video in scope.Videos)
        {
            var analysis = scope.Analyses.GetValueOrDefault(video.Id);
            IReadOnlySet<int> crops = analysis is { Status: VideoAnalysisStatus.Ready }
                ? await analyses.GetCropTrackletsAsync(analysis.Id, cancellationToken)
                : new HashSet<int>();
            // Con qué modelos se analizó (entrenamientos y huellas) es cosa del administrador.
            parts.Add(VideoAnalysisMapper.ToDto(scope.Squad, video, analysis, crops, hints, showModels: currentUser.IsAdmin));
        }

        // Si nadie atiende la cola (no hay ningún analizador encendido) lo pendiente se quedaría «en cola» sin más: la
        // app lo avisa.
        var seen = await analyzers.LastSeenAsync(cancellationToken);
        var online = VideoAnalyzerHeartbeat.IsOnline(seen, clock.GetUtcNow());
        return new MatchVideoAnalysisDto(Enabled, scope.CanManage, parts, online, seen)
        {
            OfficialSheetClosed = sheet is { IsAvailable: true },
            OfficialSheetProvisional = sheet is { IsProvisional: true },
            Stamp = VideoAnalysisStamp.Of(scope.Videos.Select(v => VideoAnalysisStamp.Row(v, scope.Analyses.GetValueOrDefault(v.Id))), online),
        };
    }

    // Con el acta oficial cerrada, la línea de nuestro lado de cada uno de estos jugadores de la plantilla (cruzados por
    // nombre); vacío si no la hay o es provisional (le pueden faltar los cambios y los goles).
    public async Task<IReadOnlyDictionary<Guid, OfficialSheetLine>> OfficialLinesAsync(
        VideoAnalysisScope scope, IEnumerable<SquadPlayer> candidates, CancellationToken cancellationToken)
    {
        var sheet = await sheets.GetByMatchAsync(scope.Match.Id, cancellationToken);
        if (sheet is not { IsAvailable: true }) return new Dictionary<Guid, OfficialSheetLine>();
        return SheetMatcher.Match(candidates, sheet.LinesOf(OurSide(scope)));
    }

    public static MatchSide OurSide(VideoAnalysisScope scope) => scope.Match.IsHome(scope.Squad.TeamId) ? MatchSide.Home : MatchSide.Away;

    // El jugador del vídeo lleva el dorsal del acta oficial; su ficha es la que se cruza (por nombre) con la línea del
    // acta de nuestro lado que lleva ese dorsal. Un dorsal repetido en el acta no propone a nadie. Con el acta cerrada,
    // también los minutos de cada dorsal de los dos lados.
    private static VideoSheetHints Hints(VideoAnalysisScope scope, OfficialMatchSheet? sheet)
    {
        var side = OurSide(scope);
        if (sheet is null || !sheet.HasLineups) return new VideoSheetHints(side, new Dictionary<int, Guid>());

        var lines = sheet.LinesOf(side).Where(l => l.ShirtNumber is not null).ToList();
        var repeated = lines.GroupBy(l => l.ShirtNumber!.Value).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        var byShirt = SheetMatcher.Match(scope.Squad.Players, lines)
            .Where(m => !repeated.Contains(m.Value.ShirtNumber!.Value))
            .ToDictionary(m => m.Value.ShirtNumber!.Value, m => m.Key);
        var minutes = !sheet.IsAvailable
            ? new Dictionary<(MatchSide, int), int>()
            : sheet.Lines
                .Where(l => l.ShirtNumber is not null)
                .GroupBy(l => (l.Side, l.ShirtNumber!.Value))
                .Where(g => g.Count() == 1)
                .ToDictionary(g => g.Key, g => g.Single().MinutesPlayed);
        return new VideoSheetHints(side, byShirt) { SheetMinutes = minutes };
    }
}

internal sealed record VideoAnalysisScope(
    Squad Squad, Match Match, bool CanManage, IReadOnlyList<MatchVideo> Videos, IReadOnlyDictionary<Guid, MatchVideoAnalysis> Analyses);
