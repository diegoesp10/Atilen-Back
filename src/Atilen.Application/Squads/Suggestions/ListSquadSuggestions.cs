using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Matches;
using Atilen.Domain.Performances;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;

namespace Atilen.Application.Squads.Suggestions;

public sealed record ListSquadSuggestionsQuery(Guid SquadId) : IQuery<IReadOnlyList<SuggestionDto>>;

internal sealed class ListSquadSuggestionsHandler(
    ICurrentUser currentUser,
    ISquadStore squads,
    IMatchStore matches,
    ITeamStore teams,
    ICoachStore coaches,
    IClubStore clubs,
    IPerformanceStore performances,
    IPerformanceSuggestionStore suggestions,
    TimeProvider clock) : IQueryHandler<ListSquadSuggestionsQuery, IReadOnlyList<SuggestionDto>>
{
    public async Task<IReadOnlyList<SuggestionDto>> Handle(ListSquadSuggestionsQuery query, CancellationToken cancellationToken)
    {
        // El administrador también las lee; resolverlas sigue siendo solo del club o del cuerpo técnico.
        var squad = currentUser.IsAdmin
            ? await squads.GetByIdAsync(query.SquadId, cancellationToken) ?? throw new NotFoundException(ErrorCode.SquadNotFound, query.SquadId)
            : await Resolvers.SquadForManagerAsync(squads, currentUser, clubs, query.SquadId, clock, cancellationToken);
        var list = await suggestions.GetBySquadAsync(squad.Id, cancellationToken);
        return await SuggestionMapper.ToDtosAsync(list, squad, matches, teams, performances, coaches, clubs, cancellationToken);
    }
}
