using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Squads;
using Atilen.Domain.Trainings;
using FluentValidation;

namespace Atilen.Application.Trainings;

// Cada línea es de un jugador de la plantilla o de uno de prueba apuntado a la sesión.
public sealed record AttendanceInput(Guid? SquadPlayerId, Guid? TrialPlayerId, AttendanceStatus Status, string? Reason)
{
    public bool HasOneTarget => (SquadPlayerId is { } s && s != Guid.Empty) ^ (TrialPlayerId is { } t && t != Guid.Empty);
}

public sealed record SetAttendanceCommand(Guid SquadId, Guid SessionId, IReadOnlyList<AttendanceInput> Entries) : ICommand<TrainingSessionDto>;

internal sealed class SetAttendanceValidator : AbstractValidator<SetAttendanceCommand>
{
    public SetAttendanceValidator()
    {
        RuleFor(x => x.SquadId).NotEmpty();
        RuleFor(x => x.SessionId).NotEmpty();
        RuleFor(x => x.Entries).NotNull();
        // Una línea por jugador o jugador a prueba: una plantilla no pasa de unas decenas; miles de líneas solo cargarían el servidor.
        RuleFor(x => x.Entries.Count).LessThanOrEqualTo(TrainingCatalog.MaxAttendanceEntries).When(x => x.Entries is not null)
            .WithCatalogMessage(ErrorCode.CommonOutOfRange, "Asistencia", 1, TrainingCatalog.MaxAttendanceEntries);
        RuleForEach(x => x.Entries).ChildRules(entry =>
        {
            entry.RuleFor(e => e.HasOneTarget).Equal(true).WithCatalogMessage(ErrorCode.TrainingAttendanceTarget);
            entry.RuleFor(e => e.Status).IsInEnum();
            entry.RuleFor(e => e.Reason).MaximumLength(200);
        });
    }
}

internal sealed class SetAttendanceHandler(ICurrentUser currentUser, ISquadStore squads, IClubStore clubs, ITrainingStore trainings, ITrialPlayerStore trials, IUnitOfWork unitOfWork, IInjuryStore injuries, TimeProvider clock)
    : ICommandHandler<SetAttendanceCommand, TrainingSessionDto>
{
    public async Task<TrainingSessionDto> Handle(SetAttendanceCommand command, CancellationToken cancellationToken)
    {
        var squad = await Resolvers.SquadForStaffAsync(squads, currentUser, clubs, command.SquadId, clock, cancellationToken);
        var session = await TrainingAccess.SessionOfAsync(squad, command.SessionId, trainings, cancellationToken);
        var now = clock.GetUtcNow();
        session.EnsureAttendanceFor(squad.ActivePlayers, now);
        await TrainingAccess.EnsureNotInjuredAsync(squad, session, command.Entries.Where(e => e.SquadPlayerId is not null).Select(e => e.SquadPlayerId!.Value), injuries, cancellationToken);
        foreach (var entry in command.Entries)
        {
            if (entry.SquadPlayerId is { } squadPlayerId)
            {
                var player = squad.Players.FirstOrDefault(p => p.Id == squadPlayerId)
                    ?? throw new NotFoundException(ErrorCode.SquadPlayerNotFound, squadPlayerId);
                // De quien causó baja solo se corrige la lista de cuando era de la plantilla; una línea suya de después
                // (de una pantalla abierta antes de la baja) no cuenta y se ignora.
                if (!player.IsActive && !session.WasInSquad(player)) continue;
                session.SetAttendance(squadPlayerId, entry.Status, entry.Reason, now);
            }
            else if (entry.TrialPlayerId is { } trialPlayerId)
            {
                session.SetTrialAttendance(trialPlayerId, entry.Status, entry.Reason, now);
            }
        }
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await TrainingAccess.DetailAsync(session, squad, currentUser, clock, clubs, trials, injuries, cancellationToken);
    }
}
