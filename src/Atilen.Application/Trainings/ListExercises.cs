using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Domain.Clubs;
using Atilen.Domain.Squads;
using Atilen.Domain.Trainings;

namespace Atilen.Application.Trainings;

public sealed record ListExercisesQuery(Guid SquadId) : IQuery<IReadOnlyList<ExerciseDto>>;

internal sealed class ListExercisesHandler(ICurrentUser currentUser, ISquadStore squads, IClubStore clubs, IExerciseStore exercises, TimeProvider clock)
    : IQueryHandler<ListExercisesQuery, IReadOnlyList<ExerciseDto>>
{
    public async Task<IReadOnlyList<ExerciseDto>> Handle(ListExercisesQuery query, CancellationToken cancellationToken)
    {
        var squad = await TrainingAccess.SquadForViewerAsync(squads, clubs, currentUser, query.SquadId, clock, cancellationToken);
        return TrainingMapper.ToList(await exercises.GetBySquadAsync(squad.Id, cancellationToken));
    }
}
