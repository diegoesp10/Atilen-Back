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

public sealed record UpdateExerciseCommand(Guid SquadId, Guid ExerciseId, string Name, ExerciseType Type, int DurationMinutes, string? Description, string? Material) : ICommand<IReadOnlyList<ExerciseDto>>;

internal sealed class UpdateExerciseValidator : AbstractValidator<UpdateExerciseCommand>
{
    public UpdateExerciseValidator()
    {
        RuleFor(x => x.SquadId).NotEmpty();
        RuleFor(x => x.ExerciseId).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.DurationMinutes).InclusiveBetween(1, TrainingCatalog.MaxDurationMinutes).WithCatalogMessage(ErrorCode.ExerciseDurationRange, TrainingCatalog.MaxDurationMinutes);
        RuleFor(x => x.Description).MaximumLength(1000);
        RuleFor(x => x.Material).MaximumLength(300);
    }
}

internal sealed class UpdateExerciseHandler(ICurrentUser currentUser, ISquadStore squads, IClubStore clubs, IExerciseStore exercises, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<UpdateExerciseCommand, IReadOnlyList<ExerciseDto>>
{
    public async Task<IReadOnlyList<ExerciseDto>> Handle(UpdateExerciseCommand command, CancellationToken cancellationToken)
    {
        var squad = await Resolvers.SquadForStaffAsync(squads, currentUser, clubs, command.SquadId, clock, cancellationToken);
        var exercise = await exercises.GetByIdAsync(command.ExerciseId, cancellationToken);
        if (exercise is null || exercise.SquadId != squad.Id)
            throw new NotFoundException(ErrorCode.ExerciseNotFound, command.ExerciseId);

        exercise.Update(command.Name, command.Type, command.DurationMinutes, command.Description, command.Material, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return TrainingMapper.ToList(await exercises.GetBySquadAsync(squad.Id, cancellationToken));
    }
}
