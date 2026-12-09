using Atilen.Application.Abstractions.Videos;
using Atilen.Domain.Matches;
using Atilen.Domain.OfficialSheets;
using Atilen.Domain.Teams;
using Atilen.Domain.Videos;

namespace Atilen.Application.Videos.Analysis;

// Lo que se le cuenta al trabajador del vídeo que analiza: su etiqueta, los equipos, el campo y los dorsales del acta.
public sealed partial class VideoAnalysisProcessor
{
    private async Task<string> LabelAsync(MatchVideoAnalysis? analysis, CancellationToken cancellationToken)
    {
        if (analysis is null) return "Vídeo eliminado";
        var video = await videos.GetByIdAsync(analysis.VideoId, cancellationToken);
        return video is null ? "Vídeo eliminado" : (await LabelAsync(video, cancellationToken)).Label;
    }

    private async Task<(string Label, Match? Match, Team? Home, Team? Away)> LabelAsync(MatchVideo video, CancellationToken cancellationToken)
    {
        var part = video.Part switch
        {
            VideoPart.FirstHalf => "1ª parte",
            VideoPart.SecondHalf => "2ª parte",
            _ => "partido completo",
        };
        var match = await matches.GetByIdAsync(video.MatchId, cancellationToken);
        if (match is null) return ($"{video.Title} ({part})", null, null, null);

        var byId = (await teams.GetByIdsAsync([match.HomeTeamId, match.AwayTeamId], cancellationToken)).ToDictionary(t => t.Id);
        var home = byId.GetValueOrDefault(match.HomeTeamId);
        var away = byId.GetValueOrDefault(match.AwayTeamId);
        return ($"{home?.Name ?? "Local"} - {away?.Name ?? "Visitante"} ({part})", match, home, away);
    }

    // El campo es el del equipo local, que es donde se juega: sus medidas las apunta su club en la ficha del equipo.
    private async Task<AnalysisContext> ContextAsync(MatchVideo video, CancellationToken cancellationToken)
    {
        var (label, match, home, away) = await LabelAsync(video, cancellationToken);
        if (match is null) return new AnalysisContext(label, "Nuestro equipo", "Rival", null, null, null);

        var ours = video.TeamId == match.AwayTeamId ? away : home;
        var rival = video.TeamId == match.AwayTeamId ? home : away;
        return new AnalysisContext(
            label,
            ours?.Name ?? "Nuestro equipo",
            rival?.Name ?? "Rival",
            home?.Profile.HasPitch == true ? home.Profile.PitchLengthM : null,
            home?.Profile.HasPitch == true ? home.Profile.PitchWidthM : null,
            Roster(await sheets.GetByMatchAsync(match.Id, cancellationToken), video.Part));
    }

    // Del acta oficial (también la provisional, que ya trae las alineaciones), los que jugaron con dorsal: el analizador
    // solo da por bueno un número que esté aquí y en sus minutos. Cada parte dura la mitad de lo que jugó quien lo jugó
    // todo (90 → 45; en categorías con partes más cortas, menos).
    internal static VideoAnalysisRoster? Roster(OfficialMatchSheet? sheet, VideoPart part)
    {
        if (sheet is null || !sheet.HasLineups) return null;
        var full = sheet.Lines.Where(l => l.Played).Select(l => l.MinutesPlayed).DefaultIfEmpty(0).Max();
        var half = full >= 40 ? (int)Math.Round(full / 2.0) : 45;
        var teams = new[] { MatchSide.Home, MatchSide.Away }
            .Select(side => new VideoAnalysisRosterTeam(
                side,
                side == MatchSide.Home ? sheet.HomeTeamName : sheet.AwayTeamName,
                sheet.LinesOf(side)
                    .Where(l => l.Played && l.ShirtNumber is not null)
                    .GroupBy(l => l.ShirtNumber!.Value)
                    .Select(g => g.First())
                    .OrderBy(l => l.ShirtNumber)
                    .Select(l => new VideoAnalysisRosterPlayer(l.ShirtNumber!.Value, l.FullName, l.Started, l.Started ? null : l.MinuteIn, l.MinuteOut, l.Goals + l.PenaltyGoals))
                    .ToList()))
            .Where(t => t.Players.Count > 0)
            .ToList();
        if (teams.Count == 0) return null;

        // La provisional no trae marcador (y le pueden faltar goles): solo la cerrada dice cuántos hubo.
        if (sheet is not { IsAvailable: true, HomeGoals: { } homeGoals, AwayGoals: { } awayGoals })
            return new VideoAnalysisRoster(part, half, teams);
        var goals = sheet.Events
            .Where(e => e.Type is OfficialEventType.Goal or OfficialEventType.PenaltyGoal or OfficialEventType.OwnGoal)
            .OrderBy(e => e.Order)
            .Select(e => new VideoAnalysisGoal(
                e.Type == OfficialEventType.OwnGoal ? (e.Side == MatchSide.Home ? MatchSide.Away : MatchSide.Home) : e.Side,
                e.Minute,
                e.ExtraMinute ?? 0))
            .ToList();
        return new VideoAnalysisRoster(part, half, teams, new VideoAnalysisScore(homeGoals, awayGoals), goals);
    }

    private sealed record AnalysisContext(string Label, string OurTeam, string RivalTeam, decimal? PitchLengthM, decimal? PitchWidthM, VideoAnalysisRoster? Roster);
}
