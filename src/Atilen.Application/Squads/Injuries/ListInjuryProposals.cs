using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Domain.Clubs;
using Atilen.Domain.Matches;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;

namespace Atilen.Application.Squads.Injuries;

public sealed record ListInjuryProposalsQuery(Guid SquadId) : IQuery<IReadOnlyList<InjuryProposalDto>>;

internal sealed class ListInjuryProposalsHandler(
    ICurrentUser currentUser, ISquadStore squads, IClubStore clubs, IInjuryProposalStore proposals, IMatchStore matches, ITeamStore teams,
    IInjuryTypeStore types, IBodySiteStore sites, TimeProvider clock) : IQueryHandler<ListInjuryProposalsQuery, IReadOnlyList<InjuryProposalDto>>
{
    public async Task<IReadOnlyList<InjuryProposalDto>> Handle(ListInjuryProposalsQuery query, CancellationToken cancellationToken)
    {
        var squad = await InjuryProposalAccess.SquadForManagerOrAdminAsync(squads, clubs, currentUser, query.SquadId, clock, cancellationToken);
        return await InjuryProposalAccess.ListAsync(squad, proposals, matches, teams, types, sites, cancellationToken);
    }
}
