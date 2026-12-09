using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Squads;

namespace Atilen.Application.Squads.Injuries;

public sealed record ReopenInjuryCommand(Guid SquadId, Guid InjuryId) : ICommand<IReadOnlyList<InjuryDto>>;

internal sealed class ReopenInjuryHandler(ICurrentUser currentUser, ISquadStore squads, IClubStore clubs, IInjuryStore injuries, IInjuryDocumentStore documents, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<ReopenInjuryCommand, IReadOnlyList<InjuryDto>>
{
    public async Task<IReadOnlyList<InjuryDto>> Handle(ReopenInjuryCommand command, CancellationToken cancellationToken)
    {
        var squad = await Resolvers.SquadForStaffAsync(squads, currentUser, clubs, command.SquadId, clock, cancellationToken);
        var injury = await InjuryAccess.InjuryOfAsync(squad, command.InjuryId, injuries, cancellationToken);
        InjuryAccess.EnsurePlayerInSquad(squad, injury);
        injury.EnsureNotContinued();

        var current = await injuries.GetBySquadAsync(squad.Id, cancellationToken);
        if (current.Any(i => i.IsActive && i.SquadPlayerId == injury.SquadPlayerId))
            throw new ConflictException(ErrorCode.InjuryAlreadyActive, squad.Players.FirstOrDefault(p => p.Id == injury.SquadPlayerId)?.FullName ?? "El jugador");
        // Con una recaída detrás, el alta fue real: deshacerla dejaría dos lesiones solapadas.
        if (current.Any(i => i.RelapseOfInjuryId == injury.Id))
            throw new ConflictException(ErrorCode.InjuryHasRelapse);

        injury.Reopen(clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return await InjuryAccess.ListAsync(squad, injuries, documents, clock, cancellationToken);
    }
}
