using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Clubs;
using Atilen.Domain.Matches;
using Atilen.Domain.Passes;
using Atilen.Domain.Performances;
using Atilen.Domain.Squads;
using Atilen.Domain.Videos;
using Microsoft.Extensions.Options;

namespace Atilen.Application.Passes;

public sealed record ListMatchPassesQuery(Guid SquadId, Guid MatchId) : IQuery<MatchPassesDto>;

internal sealed class ListMatchPassesHandler(
    ICurrentUser currentUser,
    ISquadStore squads,
    IClubStore clubs,
    IMatchStore matches,
    IMatchPassStore passes,
    IMatchPassPriceStore prices,
    IMatchVideoStore videos,
    IPerformanceStore performances,
    IClubPayoutAccountStore accounts,
    IOptions<PassOptions> options,
    TimeProvider clock) : IQueryHandler<ListMatchPassesQuery, MatchPassesDto>
{
    public async Task<MatchPassesDto> Handle(ListMatchPassesQuery query, CancellationToken cancellationToken)
    {
        var squad = await Resolvers.SquadForManagerAsync(squads, currentUser, clubs, query.SquadId, clock, cancellationToken);
        var club = await PassContext.OwnerClubAsync(squad, clubs, cancellationToken);
        var match = await PassContext.PlayedMatchOfSquadAsync(squad, query.MatchId, matches, clock, cancellationToken);
        var canGive = await SquadAccess.CanGrantAccessAsync(squad, currentUser, clock, clubs, cancellationToken);
        return await MatchPasses.ListAsync(squad, club, match, canGive, options.Value, passes, prices, videos, performances, accounts, clock, cancellationToken);
    }
}
