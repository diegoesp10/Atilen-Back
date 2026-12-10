using static Atilen.Api.Tests.Isolation.Probe;

namespace Atilen.Api.Tests.Isolation.Probes;

// Los partidos de la plantilla privada del club B: estadísticas, acta, propuestas de su jugador, pases y análisis de vídeo.
internal static class SquadMatchProbes
{
    private static string Squad(World w) => $"/api/squads/{w.B.SquadId}";

    private static string Played(World w) => $"{Squad(w)}/matches/{w.B.PlayedMatchId}";

    private static object SheetEntry(Guid squadPlayerId) => new
    {
        squadPlayerId,
        played = true,
        started = true,
        minutesPlayed = 90,
        goals = 1,
        assists = 0,
        shots = 2,
        shotsOnTarget = 1,
        keyPasses = 1,
        tackles = 0,
        interceptions = 0,
        saves = 0,
        yellowCards = 0,
        redCard = false,
        notes = (string?)null,
    };

    public static IEnumerable<Probe> All =>
    [
        Post("SuggestPerformance", Actor.PlayerB, _ => "/api/players/me/suggestions", w => new
            {
                matchId = w.B.PlayedMatchId,
                started = true,
                minutesPlayed = 90,
                goals = 1,
                assists = 0,
                shots = 2,
                shotsOnTarget = 1,
                keyPasses = 0,
                tackles = 0,
                interceptions = 0,
                saves = 0,
                yellowCards = 0,
                redCard = false,
                message = "Marqué yo",
            })
            .Creates("suggestion")
            .StrangersStopAt("sheet.team_not_involved"),
        Put("RecordMatchSheet", Actor.CoachB, w => $"{Played(w)}/sheet", w => new { entries = new[] { SheetEntry(w.B.LinkedSquadPlayerId) } })
            .Prepares(),
        Post("CreateMatchPass", Actor.CoachB, w => $"{Played(w)}/passes", _ => new { includesSheet = true, includesVideo = false, allowsDownload = false, priceCents = (int?)null, recipient = "Familia de B" })
            .Creates("matchPass"),

        Get("ListSquadMatches", Actor.CoachB, w => $"{Squad(w)}/matches"),
        // La página pública del partido: el acta interna de B solo la ven los de dentro.
        Get("GetMatch", Actor.CoachB, w => $"/api/matches/{w.B.PlayedMatchId}").Shows(w => w.B.LinkedSquadPlayerId.ToString()),
        Get("GetMatchSheet", Actor.CoachB, w => $"{Played(w)}/sheet"),
        Get("CompareMatchSheet", Actor.CoachB, w => $"{Played(w)}/sheet/comparison"),
        Get("GetSquadSeasonTable", Actor.CoachB, w => $"{Squad(w)}/season-table"),
        Get("GetSquadDiscipline", Actor.CoachB, w => $"{Squad(w)}/discipline"),
        Get("GetSquadStats", Actor.CoachB, w => $"{Squad(w)}/stats"),
        Get("GetSquadTeamStats", Actor.CoachB, w => $"{Squad(w)}/team-stats"),
        Get("GetSquadPlayerProfile", Actor.CoachB, w => $"{Squad(w)}/players/{w.B.LinkedSquadPlayerId}/profile"),
        Get("GetSquadPlayerLeagueComparison", Actor.CoachB, w => $"{Squad(w)}/players/{w.B.LinkedSquadPlayerId}/league"),
        Get("GetSquadTimeline", Actor.CoachB, w => $"{Squad(w)}/timeline"),
        Get("ListSquadSuggestions", Actor.CoachB, w => $"{Squad(w)}/suggestions"),
        Get("ListMatchPasses", Actor.CoachB, w => $"{Played(w)}/passes"),
        Get("SearchPassRecipients", Actor.CoachB, w => $"{Squad(w)}/pass-recipients?q=jug"),
        Get("GetSquadFederationRosterSource", Actor.CoachB, w => $"{Squad(w)}/players/import"),
        // El enlace con la web de la federación sale de descargar actas, que en las pruebas está apagado.
        Post("PreviewSquadFederationRoster", Actor.CoachB, w => $"{Squad(w)}/players/import/preview")
            .OwnerStopsAt("federation_roster.team_not_linked"),
        Get("GetMatchVideoAnalysis", Actor.CoachB, w => $"{Played(w)}/video-analysis"),
        Get("GetMatchVideoAnalysisStamp", Actor.CoachB, w => $"{Played(w)}/video-analysis/stamp"),
        // Sin vídeos analizados en las pruebas: el análisis apagado y nada que pausar, reanudar, cancelar, recortar ni volcar.
        Get("GetMatchVideoAnalysisCrop", Actor.CoachB, w => $"{Played(w)}/video-analysis/crops/1")
            .OwnerStopsAt("video_analysis.crop_not_found"),

        Put("RecordTeamMatchStats", Actor.CoachB, w => $"{Played(w)}/team-stats", _ => new
        {
            possessionPct = 55,
            cornersFor = 4,
            cornersAgainst = 2,
            shotsFor = 10,
            shotsAgainst = 6,
            shotsOnTargetFor = 5,
            shotsOnTargetAgainst = 2,
            offsidesFor = 1,
            offsidesAgainst = 3,
            foulsCommitted = 12,
            foulsReceived = 9,
            setPieceGoalsFor = 0,
            setPieceGoalsAgainst = 0,
            notes = (string?)null,
        }),
        Post("ResolveSuggestion", Actor.CoachB, w => $"{Squad(w)}/suggestions/{w["suggestion"]}/resolve", _ => new { approve = false, note = "Fue de B" }),
        Post("ImportSquadFederationRoster", Actor.CoachB, w => $"{Squad(w)}/players/import", _ => new { players = new[] { new { fullName = "Federado nuevo de B", position = "Defender" } } })
            .OwnerStopsAt("federation_roster.team_not_linked"),
        Post("RequestMatchVideoAnalysis", Actor.CoachB, w => $"{Played(w)}/video-analysis", _ => new { })
            .OwnerStopsAt("video_analysis.disabled"),
        Post("PauseMatchVideoAnalysis", Actor.CoachB, w => $"{Played(w)}/video-analysis/pause", _ => new { })
            .OwnerStopsAt("video_analysis.not_pausable"),
        Post("ResumeMatchVideoAnalysis", Actor.CoachB, w => $"{Played(w)}/video-analysis/resume", _ => new { })
            .OwnerStopsAt("video_analysis.not_paused"),
        Post("CancelMatchVideoAnalysis", Actor.CoachB, w => $"{Played(w)}/video-analysis/cancel", _ => new { })
            .OwnerStopsAt("video_analysis.not_active"),
        Post("ApplyMatchVideoAnalysis", Actor.CoachB, w => $"{Played(w)}/video-analysis/apply", w => new
            {
                videos = new[] { new { videoId = Guid.NewGuid(), ourTeam = 1, players = new[] { new { tracklet = 1, squadPlayerId = w.B.LinkedSquadPlayerId } } } },
            })
            .OwnerStopsAt("video.not_found"),
        Delete("RevokeMatchPass", Actor.CoachB, w => $"{Played(w)}/passes/{w["matchPass"]}"),
    ];
}
