using System.ComponentModel;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Squads;

namespace Atilen.Application.Squads.Injuries;

public sealed record CloseInjuryCommand(
    Guid SquadId,
    Guid InjuryId,
    [property: Description("Fecha del alta; por defecto hoy.")]
    DateOnly? ReturnedOn) : ICommand<IReadOnlyList<InjuryDto>>;

internal sealed class CloseInjuryHandler(ICurrentUser currentUser, ISquadStore squads, IClubStore clubs, IInjuryStore injuries, IInjuryDocumentStore documents, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<CloseInjuryCommand, IReadOnlyList<InjuryDto>>
{
    public async Task<IReadOnlyList<InjuryDto>> Handle(CloseInjuryCommand command, CancellationToken cancellationToken)
    {
        var squad = await Resolvers.SquadForStaffAsync(squads, currentUser, clubs, command.SquadId, clock, cancellationToken);
        var injury = await InjuryAccess.InjuryOfAsync(squad, command.InjuryId, injuries, cancellationToken);
        InjuryAccess.EnsurePlayerInSquad(squad, injury);
        injury.EnsureNotContinued();

        var returnedOn = command.ReturnedOn ?? SquadAccess.Today(clock);
        InjuryAccess.EnsureNotFuture(returnedOn, ErrorCode.InjuryReturnInFuture, clock);
        injury.Close(returnedOn, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return await InjuryAccess.ListAsync(squad, injuries, documents, clock, cancellationToken);
    }
}
