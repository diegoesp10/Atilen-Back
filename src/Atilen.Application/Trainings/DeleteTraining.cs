using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Alerts;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Squads;
using Atilen.Domain.Trainings;

namespace Atilen.Application.Trainings;

public sealed record DeleteTrainingCommand(Guid SquadId, Guid SessionId) : ICommand<bool>;

internal sealed class DeleteTrainingHandler(
    ICurrentUser currentUser, ISquadStore squads, IClubStore clubs, ITrainingStore trainings, IAlertStore alerts, IInjuryStore injuries, IUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<DeleteTrainingCommand, bool>
{
    public async Task<bool> Handle(DeleteTrainingCommand command, CancellationToken cancellationToken)
    {
        var squad = await Resolvers.SquadForStaffAsync(squads, currentUser, clubs, command.SquadId, clock, cancellationToken);
        var session = await TrainingAccess.SessionOfAsync(squad, command.SessionId, trainings, cancellationToken);

        // Se borra de una en una y solo lo que no ha acabado: lo ya entrenado es historia (y cuenta en la asistencia).
        var now = clock.GetUtcNow();
        session.EnsureEditable(now);
        // Si alguien se lesionó en ella (estaba en curso), la lesión se queda, ya sin saber dónde fue.
        foreach (var injury in await injuries.GetByTrainingSessionAsync(session.Id, cancellationToken))
            injury.ForgetOccasion(now);
        trainings.Remove(session);

        // Anular una sesión en curso no le cambia nada al jugador: solo se avisa si aún no había empezado.
        if (!session.HasStarted(now))
            await TrainingCalls.CancelledAsync(squad, session, alerts, now, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return true;
    }
}
