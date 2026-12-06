using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Common;
using Atilen.Domain.Clubs;
using Atilen.Domain.Highlights;
using Atilen.Domain.Matches;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;

namespace Atilen.Application.Highlights;

// Arma las jugadas de una biblioteca de una vez: recortes, partidos, equipos y plantillas se piden juntos, no por jugada.
internal sealed class HighlightCards(
    IHighlightClipStore clips,
    IMatchStore matches,
    ITeamStore teams,
    ISquadStore squads,
    IClubStore clubs,
    ICurrentUser currentUser,
    TimeProvider clock)
{
    public async Task<HighlightDto> OneAsync(Highlight highlight, CancellationToken cancellationToken) =>
        (await ManyAsync([highlight], cancellationToken))[0];

    public async Task<IReadOnlyList<HighlightDto>> ManyAsync(IReadOnlyList<Highlight> list, CancellationToken cancellationToken)
    {
        if (list.Count == 0) return [];

        var clipMap = (await clips.GetByIdsAsync(list.Select(h => h.ClipId).Distinct().ToList(), cancellationToken)).ToDictionary(c => c.Id);
        var matchMap = (await matches.GetByIdsAsync(clipMap.Values.Select(c => c.MatchId).Distinct(), cancellationToken)).ToDictionary(m => m.Id);
        var teamIds = clipMap.Values.Select(c => c.TeamId)
            .Concat(matchMap.Values.SelectMany(m => new[] { m.HomeTeamId, m.AwayTeamId }))
            .Distinct();
        var teamNames = (await teams.GetByIdsAsync(teamIds, cancellationToken)).ToDictionary(t => t.Id, t => t.Name);
        var squadMap = (await squads.GetByIdsAsync(clipMap.Values.Select(c => c.SquadId).Distinct(), cancellationToken)).ToDictionary(s => s.Id);
        var coverIds = list.Select(h => h.CoveredByClubId).OfType<Guid>().Distinct().ToList();
        var clubNames = coverIds.Count == 0
            ? new Dictionary<Guid, string>()
            : (await clubs.GetByIdsAsync(coverIds, cancellationToken)).ToDictionary(c => c.Id, c => c.Name);

        string Team(Guid id) => teamNames.GetValueOrDefault(id) ?? "Equipo";

        return list
            .Where(h => clipMap.ContainsKey(h.ClipId))
            .Select(h =>
            {
                var clip = clipMap[h.ClipId];
                var match = matchMap.GetValueOrDefault(clip.MatchId);
                var squad = squadMap.GetValueOrDefault(clip.SquadId);
                var names = squad?.Players.ToDictionary(p => p.Id, p => p.FullName) ?? [];
                var isCoach = h.OwnerCoachId is not null;
                return new HighlightDto(
                    h.Id, h.Title, h.Kind, h.Origin, h.SentByName, clip.VideoId, clip.MatchId, clip.SquadId, clip.TeamId, Team(clip.TeamId),
                    match is null ? "Partido" : $"{Team(match.HomeTeamId)} vs {Team(match.AwayTeamId)}", match?.KickoffAt,
                    clip.StartSeconds, clip.EndSeconds, clip.DurationSeconds, clip.Status, clip.Height, clip.IsReady,
                    h.Players
                        .Where(p => names.ContainsKey(p.SquadPlayerId))
                        .Select(p => new HighlightPlayerDto(p.SquadPlayerId, names[p.SquadPlayerId]))
                        .OrderBy(p => p.Name, StringComparer.CurrentCulture)
                        .ToList(),
                    isCoach && squad is not null && SquadAccess.IsStaff(squad, currentUser, clock),
                    isCoach && squad is not null,
                    h.CoveredByClubId is { } club ? clubNames.GetValueOrDefault(club) : null,
                    h.CreatedAt);
            })
            .ToList();
    }
}
