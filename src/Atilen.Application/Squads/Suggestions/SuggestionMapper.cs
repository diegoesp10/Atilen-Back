using Atilen.Application.Matches;
using Atilen.Application.Performances;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Matches;
using Atilen.Domain.Performances;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using FluentValidation;

namespace Atilen.Application.Squads.Suggestions;

internal static class SuggestionMapper
{
    public static async Task<IReadOnlyList<SuggestionDto>> ToDtosAsync(
        IReadOnlyList<PerformanceSuggestion> list,
        Squad squad,
        IMatchStore matches,
        ITeamStore teams,
        IPerformanceStore performances,
        ICoachStore coaches,
        IClubStore clubs,
        CancellationToken cancellationToken)
    {
        if (list.Count == 0) return [];

        var matchMap = (await matches.GetByIdsAsync(list.Select(s => s.MatchId).Distinct().ToList(), cancellationToken)).ToDictionary(m => m.Id);
        var teamIds = matchMap.Values.SelectMany(m => new[] { m.HomeTeamId, m.AwayTeamId }).Distinct();
        var teamMap = (await teams.GetByIdsAsync(teamIds, cancellationToken)).ToDictionary(t => t.Id);
        var performanceMap = (await performances.GetBySquadAsync(squad.Id, cancellationToken))
            .ToDictionary(p => (p.MatchId, p.SquadPlayerId));
        var coachMap = (await coaches.GetByIdsAsync(list.Where(s => s.ResolvedByCoachId is not null).Select(s => s.ResolvedByCoachId!.Value).Distinct(), cancellationToken))
            .ToDictionary(c => c.Id);
        var clubIds = list.Where(s => s.ResolvedByClubId is not null).Select(s => s.ResolvedByClubId!.Value).Distinct().ToList();
        var clubMap = clubIds.Count == 0 ? [] : (await clubs.GetByIdsAsync(clubIds, cancellationToken)).ToDictionary(c => c.Id);
        var playerMap = squad.Players.ToDictionary(p => p.Id);

        var result = new List<SuggestionDto>();
        foreach (var s in list.OrderBy(s => s.IsPending ? 0 : 1).ThenByDescending(s => s.CreatedAt))
        {
            if (!matchMap.TryGetValue(s.MatchId, out var match) || !playerMap.TryGetValue(s.SquadPlayerId, out var entry)) continue;

            string? resolvedBy = null;
            if (s.ResolvedByCoachId is { } coachId) resolvedBy = coachMap.GetValueOrDefault(coachId)?.DisplayName ?? "Cuerpo técnico";
            else if (s.ResolvedByClubId is { } clubId) resolvedBy = clubMap.GetValueOrDefault(clubId)?.Name ?? "Club";

            performanceMap.TryGetValue((s.MatchId, s.SquadPlayerId), out var current);

            result.Add(new SuggestionDto(
                s.Id, s.SquadId,
                SquadMapper.ToPlayerDto(entry, null),
                MatchMapper.ToDto(match, teamMap),
                new SuggestedStatsDto(s.Started, s.MinutesPlayed, s.Goals, s.Assists, s.Shots, s.ShotsOnTarget, s.KeyPasses, s.Tackles, s.Interceptions, s.Saves, s.YellowCards, s.RedCard),
                current is null ? null : PerformanceMapper.ToDto(current, entry),
                s.Message, s.Status, s.CreatedAt, s.ResolvedAt, resolvedBy, s.ResolutionNote));
        }
        return result;
    }
}
