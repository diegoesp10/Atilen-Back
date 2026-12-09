using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Squads.Injuries;
using Atilen.Domain.Alerts;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Squads;
using Atilen.Domain.Trainings;
using FluentValidation;

namespace Atilen.Application.Trainings;

public sealed record UpdateTrainingCommand(
    Guid SquadId, Guid SessionId, TrainingKind Kind, string? Title, DateTimeOffset StartsAt, int DurationMinutes, string? Location, string? Notes)
    : ICommand<TrainingSessionDto>;

internal sealed class UpdateTrainingValidator : AbstractValidator<UpdateTrainingCommand>
{
    public UpdateTrainingValidator()
    {
        RuleFor(x => x.SquadId).NotEmpty();
        RuleFor(x => x.SessionId).NotEmpty();
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.Title).MaximumLength(120);
        RuleFor(x => x.DurationMinutes).InclusiveBetween(TrainingCatalog.MinDurationMinutes, TrainingCatalog.MaxDurationMinutes)
            .WithCatalogMessage(ErrorCode.TrainingDurationRange, TrainingCatalog.MinDurationMinutes, TrainingCatalog.MaxDurationMinutes);
        RuleFor(x => x.Location).MaximumLength(150);
        RuleFor(x => x.Notes).MaximumLength(2000);
    }
}

internal sealed class UpdateTrainingHandler(
    ICurrentUser currentUser, ISquadStore squads, IClubStore clubs, ITrainingStore trainings, ITrialPlayerStore trials, IAlertStore alerts, IUnitOfWork unitOfWork,
    IInjuryStore injuries, TimeProvider clock)
    : ICommandHandler<UpdateTrainingCommand, TrainingSessionDto>
{
    public async Task<TrainingSessionDto> Handle(UpdateTrainingCommand command, CancellationToken cancellationToken)
    {
        var squad = await Resolvers.SquadForStaffAsync(squads, currentUser, clubs, command.SquadId, clock, cancellationToken);
        var session = await TrainingAccess.SessionOfAsync(squad, command.SessionId, trainings, cancellationToken);
        var now = clock.GetUtcNow();
        var (previousStart, previousLocation) = (session.StartsAt, session.Location);
        session.Update(command.Kind, command.Title, command.StartsAt, command.DurationMinutes, command.Location, command.Notes, now);
        // Si alguien se lesionó en ella (está en curso), su lesión copia el título y la hora de ahora.
        foreach (var injury in await injuries.GetByTrainingSessionAsync(session.Id, cancellationToken))
            injury.RefreshOccasion(InjuryOccasions.Of(session), now);
        // Solo se avisa si cambia lo que el jugador necesita para llegar (día, hora o sitio) y aún no ha pasado.
        if ((session.StartsAt != previousStart || session.Location != previousLocation) && !session.HasStarted(now) && previousStart > now)
            await TrainingCalls.MovedAsync(squad, session, previousStart, alerts, now, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await TrainingAccess.DetailAsync(session, squad, currentUser, clock, clubs, trials, injuries, cancellationToken);
    }
}
