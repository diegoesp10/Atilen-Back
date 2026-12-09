using System.ComponentModel;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Alerts;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Squads;
using Atilen.Domain.Trainings;
using FluentValidation;

namespace Atilen.Application.Trainings;

public sealed record PlanTrainingCommand(
    Guid SquadId,
    TrainingKind Kind,
    string? Title,
    DateTimeOffset StartsAt,
    int DurationMinutes,
    string? Location,
    string? Notes,
    IReadOnlyList<TrainingItemInput> Items,
    [property: Description("Días de la semana en los que se repite (Monday…Sunday); vacío = una sola sesión.")]
    IReadOnlyList<DayOfWeek> RepeatWeekdays,
    [property: Description("Hasta qué día (incluido) se repite; obligatorio con días de repetición.")]
    DateOnly? RepeatUntil) : ICommand<IReadOnlyList<TrainingSummaryDto>>;

internal sealed class PlanTrainingValidator : AbstractValidator<PlanTrainingCommand>
{
    public PlanTrainingValidator()
    {
        RuleFor(x => x.SquadId).NotEmpty();
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.Title).MaximumLength(120);
        RuleFor(x => x.DurationMinutes).InclusiveBetween(TrainingCatalog.MinDurationMinutes, TrainingCatalog.MaxDurationMinutes)
            .WithCatalogMessage(ErrorCode.TrainingDurationRange, TrainingCatalog.MinDurationMinutes, TrainingCatalog.MaxDurationMinutes);
        RuleFor(x => x.Location).MaximumLength(150);
        RuleFor(x => x.Notes).MaximumLength(2000);
        RuleFor(x => x.Items).NotNull();
        RuleFor(x => x.Items.Count).LessThanOrEqualTo(TrainingCatalog.MaxItems).WithCatalogMessage(ErrorCode.TrainingItemsTooMany, TrainingCatalog.MaxItems);
        RuleForEach(x => x.Items).SetValidator(new TrainingItemInputValidator());
        RuleFor(x => x.RepeatWeekdays).NotNull();
        RuleForEach(x => x.RepeatWeekdays).IsInEnum();
        RuleFor(x => x.RepeatUntil).NotNull().When(x => x.RepeatWeekdays.Count > 0).WithCatalogMessage(ErrorCode.TrainingRepeatWeekdays);
    }
}

internal sealed class PlanTrainingHandler(
    ICurrentUser currentUser, ISquadStore squads, ICoachStore coaches, IClubStore clubs, ITrainingStore trainings, IExerciseStore exercises, IAlertStore alerts, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<PlanTrainingCommand, IReadOnlyList<TrainingSummaryDto>>
{
    public async Task<IReadOnlyList<TrainingSummaryDto>> Handle(PlanTrainingCommand command, CancellationToken cancellationToken)
    {
        var squad = await Resolvers.SquadForStaffAsync(squads, currentUser, clubs, command.SquadId, clock, cancellationToken);
        var editor = await Resolvers.CurrentEditorAsync(currentUser, coaches, clubs, cancellationToken);
        var now = clock.GetUtcNow();
        var drafts = await TrainingAccess.DraftsAsync(command.Items, squad.Id, exercises, cancellationToken);

        var dates = command.RepeatWeekdays.Count > 0
            ? TrainingSession.SeriesDates(command.StartsAt, command.RepeatWeekdays.ToHashSet(), command.RepeatUntil ?? throw new DomainException(ErrorCode.TrainingRepeatWeekdays), TrainingClock.Zone)
            : [command.StartsAt];
        if (dates.Count == 0)
            throw new DomainException(ErrorCode.TrainingRepeatWeekdays);

        var seriesId = dates.Count > 1 ? Guid.CreateVersion7() : (Guid?)null;
        var created = new List<TrainingSession>();
        foreach (var date in dates)
        {
            var session = TrainingSession.Plan(squad, editor, command.Kind, command.Title, date, command.DurationMinutes, command.Location, command.Notes, now, seriesId);
            session.ReplaceItems(drafts, now);
            trainings.Add(session);
            created.Add(session);
        }
        await TrainingCalls.PlannedAsync(squad, created, alerts, now, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return created.Select(s => TrainingMapper.ToSummary(s, squad, null, now)).ToList();
    }
}
