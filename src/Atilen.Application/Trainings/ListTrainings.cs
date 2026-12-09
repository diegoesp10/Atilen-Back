using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Squads.Injuries;
using Atilen.Domain.Clubs;
using Atilen.Domain.Squads;
using Atilen.Domain.Trainings;

namespace Atilen.Application.Trainings;

public sealed record ListTrainingsQuery(Guid SquadId, DateOnly From, DateOnly To) : IQuery<IReadOnlyList<TrainingSummaryDto>>;

internal sealed class ListTrainingsHandler(ICurrentUser currentUser, ISquadStore squads, IClubStore clubs, ITrainingStore trainings, IInjuryStore injuries, TimeProvider clock)
    : IQueryHandler<ListTrainingsQuery, IReadOnlyList<TrainingSummaryDto>>
{
    public async Task<IReadOnlyList<TrainingSummaryDto>> Handle(ListTrainingsQuery query, CancellationToken cancellationToken)
    {
        TrainingClock.EnsureRange(query.From, query.To);
        var squad = await TrainingAccess.SquadForViewerAsync(squads, clubs, currentUser, query.SquadId, clock, cancellationToken);
        var zone = TrainingClock.Zone;
        var from = new DateTimeOffset(query.From.ToDateTime(TimeOnly.MinValue), zone.GetUtcOffset(query.From.ToDateTime(TimeOnly.MinValue)));
        var toDate = query.To.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var to = new DateTimeOffset(toDate, zone.GetUtcOffset(toDate));
        var viewer = TrainingAccess.ViewerEntry(squad, currentUser);
        var now = clock.GetUtcNow();
        var injuryView = await InjuryView.LoadAsync(squad, currentUser, clock, clubs, injuries, cancellationToken);
        return (await trainings.GetBySquadAsync(squad.Id, from, to, cancellationToken))
            .Select(s => TrainingMapper.ToSummary(s, squad, viewer, now, injuryView))
            .ToList();
    }
}
