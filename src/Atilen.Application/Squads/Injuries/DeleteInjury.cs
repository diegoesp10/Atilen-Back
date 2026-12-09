using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Medical;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Squads;
using FluentValidation;

namespace Atilen.Application.Squads.Injuries;

public sealed record DeleteInjuryCommand(Guid SquadId, Guid InjuryId) : ICommand<IReadOnlyList<InjuryDto>>;

// Con la lesión se van sus pruebas e informes: primero de la base de datos y, ya guardado, los ficheros. Si pasó abierta a
// la temporada siguiente, la de allí se queda (con su parte), ya sin enlace; si es la continuación, la de la temporada
// anterior sigue como historial y no se vuelve a pasar.
internal sealed class DeleteInjuryHandler(
    ICurrentUser currentUser, ISquadStore squads, IClubStore clubs, IInjuryStore injuries, IInjuryDocumentStore documents,
    IInjuryDocumentStorage storage, IInjuryProposalStore proposals, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<DeleteInjuryCommand, IReadOnlyList<InjuryDto>>
{
    public async Task<IReadOnlyList<InjuryDto>> Handle(DeleteInjuryCommand command, CancellationToken cancellationToken)
    {
        var squad = await Resolvers.SquadForStaffAsync(squads, currentUser, clubs, command.SquadId, clock, cancellationToken);
        var injury = await InjuryAccess.InjuryOfAsync(squad, command.InjuryId, injuries, cancellationToken);

        var attached = await documents.GetByInjuryIdsAsync([injury.Id], cancellationToken);
        foreach (var document in attached)
            documents.Remove(document);
        // Sus recaídas se quedan, ya sin enlace: lo que se borra es solo lo que se registró por error.
        var now = clock.GetUtcNow();
        foreach (var relapse in (await injuries.GetBySquadAsync(squad.Id, cancellationToken)).Where(i => i.RelapseOfInjuryId == injury.Id))
            relapse.ForgetRelapseOf(now);
        if (injury.ContinuedAt is not null && await injuries.GetContinuationAsync(injury.Id, cancellationToken) is { } continuation)
            continuation.ForgetContinues(now);
        // Si se registró desde la crónica de un partido, esa posible lesión queda descartada: no se vuelve a proponer.
        foreach (var proposal in (await proposals.GetBySquadAsync(squad.Id, cancellationToken)).Where(p => p.InjuryId == injury.Id))
            proposal.ForgetInjury(now);
        injuries.Remove(injury);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        foreach (var document in attached)
            await storage.DeleteAsync(document.StorageKey, CancellationToken.None);

        return await InjuryAccess.ListAsync(squad, injuries, documents, clock, cancellationToken);
    }
}
