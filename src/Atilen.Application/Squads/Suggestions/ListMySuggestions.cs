using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Matches;
using Atilen.Domain.Performances;
using Atilen.Domain.Players;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using FluentValidation;

namespace Atilen.Application.Squads.Suggestions;

public sealed record ListMySuggestionsQuery : IQuery<IReadOnlyList<SuggestionDto>>;

internal sealed class ListMySuggestionsHandler(
    ICurrentUser currentUser,
    IPlayerStore players,
    ISquadStore squads,
    IMatchStore matches,
    ITeamStore teams,
    ICoachStore coaches,
    IClubStore clubs,
    IPerformanceStore performances,
    IPerformanceSuggestionStore suggestions) : IQueryHandler<ListMySuggestionsQuery, IReadOnlyList<SuggestionDto>>
{
    public async Task<IReadOnlyList<SuggestionDto>> Handle(ListMySuggestionsQuery query, CancellationToken cancellationToken)
    {
        var player = await Resolvers.CurrentPlayerAsync(currentUser, players, cancellationToken);
        var squad = await squads.GetByPlayerAsync(player.Id, cancellationToken);
        if (squad is null) return [];

        var mine = (await suggestions.GetByPlayerAsync(player.Id, cancellationToken)).Where(s => s.SquadId == squad.Id).ToList();
        return await SuggestionMapper.ToDtosAsync(mine, squad, matches, teams, performances, coaches, clubs, cancellationToken);
    }
}
