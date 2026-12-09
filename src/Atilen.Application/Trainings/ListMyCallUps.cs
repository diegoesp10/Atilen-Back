using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Grounds;
using Atilen.Application.Matches;
using Atilen.Application.Squads.Suspensions;
using Atilen.Domain.Grounds;
using Atilen.Domain.Matches;
using Atilen.Domain.Players;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using Atilen.Domain.Trainings;
using FluentValidation;

namespace Atilen.Application.Trainings;

public sealed record ListMyCallUpsQuery : IQuery<IReadOnlyList<MyCallUpDto>>;

internal sealed class ListMyCallUpsHandler(
    ICurrentUser currentUser, IPlayerStore players, ISquadStore squads, IMatchStore matches, ITeamStore teams, ICallUpStore callUps, IGroundStore grounds,
    IInjuryStore injuries, SuspensionReader suspensions, TimeProvider clock)
    : IQueryHandler<ListMyCallUpsQuery, IReadOnlyList<MyCallUpDto>>
{
    // Las convocatorias publicadas de los partidos que quedan y las de la última semana.
    private static readonly TimeSpan KeepAfterKickoff = TimeSpan.FromDays(7);

    public async Task<IReadOnlyList<MyCallUpDto>> Handle(ListMyCallUpsQuery query, CancellationToken cancellationToken)
    {
        var player = await Resolvers.CurrentPlayerAsync(currentUser, players, cancellationToken);
        var squad = await squads.GetByPlayerAsync(player.Id, cancellationToken);
        if (squad?.PlayerEntryOf(player.Id) is not { } entry) return [];

        var now = clock.GetUtcNow();
        var published = await callUps.GetPublishedBySquadAsync(squad.Id, cancellationToken);
        if (published.Count == 0) return [];

        var matchMap = (await matches.GetByIdsAsync(published.Select(c => c.MatchId), cancellationToken)).ToDictionary(m => m.Id);
        var teamIds = matchMap.Values.SelectMany(m => new[] { m.HomeTeamId, m.AwayTeamId }).Distinct();
        var teamMap = (await teams.GetByIdsAsync(teamIds, cancellationToken)).ToDictionary(t => t.Id);
        var teamName = teamMap.GetValueOrDefault(squad.TeamId)?.Name ?? "Tu equipo";
        var groundIds = published.Select(c => c.MeetGroundId).OfType<Guid>().Distinct().ToList();
        var groundMap = groundIds.Count == 0 ? new Dictionary<Guid, Ground>() : (await grounds.GetByIdsAsync(groundIds, cancellationToken)).ToDictionary(g => g.Id);
        var own = await CallUps.OwnInjuriesAsync(squad, entry, injuries, SquadAccess.Today(clock), cancellationToken);
        var sanctions = await suspensions.LoadAsync(squad, cancellationToken);

        return published
            .Where(c => matchMap.ContainsKey(c.MatchId) && matchMap[c.MatchId].KickoffAt >= now - KeepAfterKickoff)
            .Select(c => (CallUp: c, Match: matchMap[c.MatchId], Line: c.EntryOf(entry.Id)))
            .Where(x => x.Line is not null)
            .OrderBy(x => x.Match.KickoffAt)
            .Select(x => new MyCallUpDto(x.CallUp.Id, squad.Id, teamName, MatchMapper.ToDto(x.Match, teamMap), x.CallUp.MeetAt,
                x.CallUp.MeetGroundId is { } g && groundMap.TryGetValue(g, out var ground) ? GroundDto.From(ground) : null, x.CallUp.MeetPlace, x.CallUp.Notes,
                x.CallUp.PublishedAt ?? x.CallUp.UpdatedAt, x.Match.KickoffAt <= now,
                TrainingMapper.WithSuspension(TrainingMapper.WithInjury(TrainingMapper.ToDto(x.Line!, entry), x.Match.KickoffAt, x.Match.Id, own), x.Match.Id, sanctions)))
            .ToList();
    }
}
