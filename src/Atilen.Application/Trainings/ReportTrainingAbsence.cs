using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Alerts;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Players;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using Atilen.Domain.Trainings;
using FluentValidation;

namespace Atilen.Application.Trainings;

// El jugador avisa de que no va a un entrenamiento (o de que al final sí).
public sealed record ReportTrainingAbsenceCommand(Guid SessionId, bool WillMiss, string? Reason) : ICommand<TrainingSessionDto>;

internal sealed class ReportTrainingAbsenceValidator : AbstractValidator<ReportTrainingAbsenceCommand>
{
    public ReportTrainingAbsenceValidator()
    {
        RuleFor(x => x.SessionId).NotEmpty();
        RuleFor(x => x.Reason).MaximumLength(200);
    }
}

internal sealed class ReportTrainingAbsenceHandler(
    ICurrentUser currentUser, IPlayerStore players, ISquadStore squads, IClubStore clubs, ITrainingStore trainings, ITrialPlayerStore trials, ITeamStore teams,
    IAlertStore alerts, IUnitOfWork unitOfWork, IInjuryStore injuries, TimeProvider clock)
    : ICommandHandler<ReportTrainingAbsenceCommand, TrainingSessionDto>
{
    public async Task<TrainingSessionDto> Handle(ReportTrainingAbsenceCommand command, CancellationToken cancellationToken)
    {
        var player = await Resolvers.CurrentPlayerAsync(currentUser, players, cancellationToken);
        var session = await trainings.GetByIdAsync(command.SessionId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.TrainingNotFound, command.SessionId);
        var squad = await squads.GetByIdAsync(session.SquadId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.SquadNotFound, session.SquadId);
        var entry = squad.PlayerEntryOf(player.Id)
            ?? throw new ForbiddenException(ErrorCode.SquadPrivate);

        var now = clock.GetUtcNow();
        session.EnsureAttendanceFor(squad.ActivePlayers, now);
        await TrainingAccess.EnsureNotInjuredAsync(squad, session, [entry.Id], injuries, cancellationToken);
        var attendance = session.ReportOwnAbsence(entry.Id, command.WillMiss, command.Reason, now);

        var keyPrefix = $"training-absence:{attendance.Id}";
        await StaffAlerts.ResolveAsync(squad, clubs, alerts, keyPrefix, clock, cancellationToken);
        if (command.WillMiss)
        {
            var team = await teams.GetByIdAsync(squad.TeamId, cancellationToken);
            var when = TimeZoneInfo.ConvertTime(session.StartsAt, TrainingClock.Zone).ToString("dd/MM HH:mm");
            var reason = string.IsNullOrWhiteSpace(attendance.Reason) ? "" : $" Motivo: {attendance.Reason}.";
            await StaffAlerts.RaiseAsync(squad, clubs, alerts, AlertKind.TrainingAbsence, $"{keyPrefix}:{now.UtcTicks}",
                $"{entry.FullName} falta al entrenamiento",
                $"{entry.FullName} avisa de que no va al entrenamiento del {when} ({session.Title}) de {team?.Name ?? "su equipo"}.{reason}",
                $"/plantillas/{squad.Id}/agenda?sesion={session.Id}", DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(session.StartsAt, TrainingClock.Zone).DateTime), clock, cancellationToken);
        }
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return await TrainingAccess.DetailAsync(session, squad, currentUser, clock, clubs, trials, injuries, cancellationToken);
    }
}
