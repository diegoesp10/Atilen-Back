using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Domain.Clubs;
using Atilen.Domain.Squads;
using Atilen.Domain.Trainings;

namespace Atilen.Application.Trainings;

public sealed record GetTrainingQuery(Guid SquadId, Guid SessionId) : IQuery<TrainingSessionDto>;

internal sealed class GetTrainingHandler(ICurrentUser currentUser, ISquadStore squads, IClubStore clubs, ITrainingStore trainings, ITrialPlayerStore trials, IInjuryStore injuries, TimeProvider clock)
    : IQueryHandler<GetTrainingQuery, TrainingSessionDto>
{
    public async Task<TrainingSessionDto> Handle(GetTrainingQuery query, CancellationToken cancellationToken)
    {
        var squad = await TrainingAccess.SquadForViewerAsync(squads, clubs, currentUser, query.SquadId, clock, cancellationToken);
        var session = await TrainingAccess.SessionOfAsync(squad, query.SessionId, trainings, cancellationToken);
        return await TrainingAccess.DetailAsync(session, squad, currentUser, clock, clubs, trials, injuries, cancellationToken);
    }
}
