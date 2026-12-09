using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Domain.Clubs;
using Atilen.Domain.Squads;
using FluentValidation;

namespace Atilen.Application.Squads.Injuries;

public sealed record ListSquadInjuriesQuery(Guid SquadId) : IQuery<IReadOnlyList<InjuryDto>>;

internal sealed class ListSquadInjuriesHandler(ICurrentUser currentUser, ISquadStore squads, IClubStore clubs, IInjuryStore injuries, IInjuryDocumentStore documents, TimeProvider clock)
    : IQueryHandler<ListSquadInjuriesQuery, IReadOnlyList<InjuryDto>>
{
    public async Task<IReadOnlyList<InjuryDto>> Handle(ListSquadInjuriesQuery query, CancellationToken cancellationToken)
    {
        var squad = await InjuryAccess.SquadForViewerAsync(squads, clubs, currentUser, query.SquadId, clock, cancellationToken);
        var visible = await InjuryAccess.VisibleSquadPlayersAsync(squad, currentUser, clock, clubs, cancellationToken);
        return (await InjuryAccess.ListAsync(squad, injuries, documents, clock, cancellationToken)).Where(i => visible(i.SquadPlayerId)).ToList();
    }
}
