using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Licensing;
using Atilen.Application.Teams;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Highlights;
using Atilen.Domain.Matches;
using Atilen.Domain.Teams;
using Atilen.Domain.Videos;

namespace Atilen.Application.Videos;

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
                var (clip, named) = (c.Clip, c.Holders.Count > 0 ? c.Holders[0] : null);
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
