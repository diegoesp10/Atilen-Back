using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Squads;
using Atilen.Domain.Trainings;

namespace Atilen.Application.Trainings;

public sealed record DeleteExerciseCommand(Guid SquadId, Guid ExerciseId) : ICommand<IReadOnlyList<ExerciseDto>>;

internal sealed class DeleteExerciseHandler(ICurrentUser currentUser, ISquadStore squads, IClubStore clubs, IExerciseStore exercises, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<DeleteExerciseCommand, IReadOnlyList<ExerciseDto>>
{
    public async Task<IReadOnlyList<ExerciseDto>> Handle(DeleteExerciseCommand command, CancellationToken cancellationToken)
    {
        var squad = await Resolvers.SquadForStaffAsync(squads, currentUser, clubs, command.SquadId, clock, cancellationToken);
        var exercise = await exercises.GetByIdAsync(command.ExerciseId, cancellationToken);
        if (exercise is null || exercise.SquadId != squad.Id)
            throw new NotFoundException(ErrorCode.ExerciseNotFound, command.ExerciseId);

        await exercises.RemoveAsync(exercise, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return TrainingMapper.ToList(await exercises.GetBySquadAsync(squad.Id, cancellationToken));
    }
}
