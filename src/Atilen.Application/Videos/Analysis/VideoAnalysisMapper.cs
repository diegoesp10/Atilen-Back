using System.Text.Json;
using Atilen.Domain.Squads;
using Atilen.Domain.Videos;

namespace Atilen.Application.Videos.Analysis;

internal static class VideoAnalysisMapper
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static string CropRoute(Guid squadId, Guid matchId, Guid videoId, int tracklet, DateTimeOffset? version) =>
        $"/api/squads/{squadId}/matches/{matchId}/video-analysis/crops/{tracklet}?videoId={videoId}&v={version?.ToUnixTimeSeconds() ?? 0}";

    public static VideoAnalysisPartDto ToDto(
        Squad squad, MatchVideo video, MatchVideoAnalysis? analysis, IReadOnlySet<int> crops, VideoSheetHints? hints = null, bool showModels = false)
    {
        hints ??= VideoSheetHints.None;
        var state = analysis?.Status switch
        {
            VideoAnalysisStatus.Pending => VideoAnalysisState.Pending,
            VideoAnalysisStatus.Running => VideoAnalysisState.Running,
            VideoAnalysisStatus.Ready => VideoAnalysisState.Ready,
            VideoAnalysisStatus.Failed => VideoAnalysisState.Failed,
            VideoAnalysisStatus.Cancelled => VideoAnalysisState.Cancelled,
            VideoAnalysisStatus.Paused => VideoAnalysisState.Paused,
            _ => MatchVideoAnalysis.CanAnalyze(video) ? VideoAnalysisState.NotRequested : VideoAnalysisState.WaitingForVideo,
        };

        var proposal = analysis is { Status: VideoAnalysisStatus.Ready, ProposalJson: { } json } ? VideoProposal.Parse(json) : null;
        var assignments = Assignments(analysis?.AssignmentsJson);
        var squadPlayers = squad.Players.Select(p => p.Id).ToHashSet();

        var identified = proposal is { Identified: true };
        var suggestedTeam = proposal?.TeamOn(hints.OurSide);

        var teams = proposal?.Teams
            .Select(t => new VideoAnalysisTeamDto(
                t.Index, t.Side, t.Color, proposal.Players.Count(p => p.Team == t.Index), t.PossessionPct, t.PossessionConfidence, t.PossessionBallPct, t.Shots, t.ShotsOnTarget,
                t.Corners, t.ThrowIns, t.GoalKicks, t.Goals, t.Fouls, t.Offsides, t.Moments))
            .ToList() ?? [];

        var players = proposal?.Players
            .OrderBy(p => p.Team)
            .ThenBy(p => identified ? p.ShirtNumber ?? 100 : 0)
            .ThenByDescending(p => p.MinutesVisible).ThenBy(p => p.Tracklet)
            .Select(p => new VideoAnalysisPlayerDto(
                p.Tracklet, p.Team, p.Goalkeeper,
                crops.Contains(p.Tracklet) ? CropRoute(squad.Id, video.MatchId, video.Id, p.Tracklet, analysis!.FinishedAt) : null,
                p.MinutesVisible, p.From, p.To, p.DistanceM, p.ShirtNumber, p.Actions,
                assignments.TryGetValue(p.Tracklet, out var assigned) && squadPlayers.Contains(assigned) ? assigned : null,
                p.SheetName,
                p.ShirtConfidence,
                identified && p.ShirtFromVideo && p.Team == suggestedTeam && p.ShirtNumber is { } shirt
                    && hints.SquadPlayerByShirt.TryGetValue(shirt, out var suggested) && squadPlayers.Contains(suggested)
                    ? suggested
                    : null,
                identified && p.ShirtFromVideo && p.ShirtNumber is { } number && proposal.Team(p.Team)?.Side is { } teamSide
                    && hints.SheetMinutes.TryGetValue((teamSide, number), out var sheetMinutes)
                    ? sheetMinutes
                    : null,
                p.Moments))
            .ToList() ?? [];

        // Desde Ojeador 2.3.0 el balón se mide sobre el tiempo en juego: mientras está parado, no verlo no baja la calidad.
        var inPlay = proposal?.BallInPlay;
        var quality = analysis is { Status: VideoAnalysisStatus.Ready, Frames: { } frames, BallFramesPct: { } ball, CalibratedFramesPct: { } calibrated }
            ? new VideoAnalysisQualityDto(
                frames, ball, calibrated, analysis.AnalyzedSeconds ?? 0,
                (inPlay?.SeenPct ?? ball) < MatchVideoAnalysis.LowBallFramesPct, calibrated < MatchVideoAnalysis.LowCalibratedFramesPct,
                analysis.PitchLengthM, analysis.PitchWidthM, analysis.GenericPitch,
                analysis.ReadFramesPct, analysis.ReadFramesPct < MatchVideoAnalysis.LowReadFramesPct,
                inPlay?.InPlayPct, inPlay?.SeenPct, inPlay?.TrackedPct)
            : null;

        return new VideoAnalysisPartDto(
            video.Id, video.Part, video.Title, video.Status, video.ProcessingProgress, video.DurationSeconds, state,
            analysis?.Progress ?? 0, analysis?.Error, analysis?.RequestedAt, analysis?.StartedAt, analysis?.FinishedAt,
            analysis?.AnalyzerName, analysis?.AnalyzerVersion, showModels ? analysis?.Weights : null, quality, teams, analysis?.OurTeam, analysis?.AppliedAt, players,
            analysis is { IsActive: true } ? VideoAnalysisProcessor.ReadLive(analysis.LiveJson) : null,
            analysis is { IsActive: true } ? analysis.LiveAt : null,
            analysis is null ? [] : analysis.Log,
            analysis?.PausedAt,
            analysis?.PausedSeconds ?? 0,
            analysis is { Status: VideoAnalysisStatus.Paused, IsWorking: true },
            identified,
            suggestedTeam,
            identified ? proposal!.UnidentifiedSeconds : null,
            video.ContentType);
    }

    public static IReadOnlyDictionary<int, Guid> Assignments(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new Dictionary<int, Guid>();
        try
        {
            return JsonSerializer.Deserialize<Dictionary<int, Guid>>(json, Json) ?? [];
        }
        catch (JsonException)
        {
            return new Dictionary<int, Guid>();
        }
    }

    public static string AssignmentsJson(IEnumerable<KeyValuePair<int, Guid>> assignments) =>
        JsonSerializer.Serialize(assignments.ToDictionary(a => a.Key, a => a.Value), Json);
}
