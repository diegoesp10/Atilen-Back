using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Squads.Injuries;
using Atilen.Domain.Clubs;
using Atilen.Domain.Players;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using Atilen.Domain.Trainings;

namespace Atilen.Application.Trainings;

public sealed record ListMyTrainingsQuery : IQuery<IReadOnlyList<MyTrainingDto>>;

internal sealed class ListMyTrainingsHandler(
    ICurrentUser currentUser, IPlayerStore players, ISquadStore squads, ITeamStore teams, ITrainingStore trainings, IClubStore clubs, IInjuryStore injuries, TimeProvider clock)
    : IQueryHandler<ListMyTrainingsQuery, IReadOnlyList<MyTrainingDto>>
{
    private const int Shown = 10;

    public async Task<IReadOnlyList<MyTrainingDto>> Handle(ListMyTrainingsQuery query, CancellationToken cancellationToken)
    {
        var player = await Resolvers.CurrentPlayerAsync(currentUser, players, cancellationToken);
        var squad = await squads.GetByPlayerAsync(player.Id, cancellationToken);
        if (squad is null) return [];

        var now = clock.GetUtcNow();
        var viewer = squad.PlayerEntryOf(player.Id)?.Id;
        var team = await teams.GetByIdAsync(squad.TeamId, cancellationToken);
        // Desde el principio del día: el entrenamiento de hoy sigue en la lista aunque ya haya empezado.
        var from = TimeZoneInfo.ConvertTime(now, TrainingClock.Zone).Date;
        var fromAt = new DateTimeOffset(from, TrainingClock.Zone.GetUtcOffset(from));
        var injuryView = await InjuryView.LoadAsync(squad, currentUser, clock, clubs, injuries, cancellationToken);
        return (await trainings.GetUpcomingAsync(squad.Id, fromAt, Shown, cancellationToken))
            .Select(s => new MyTrainingDto(TrainingMapper.ToSummary(s, squad, viewer, now, injuryView), team?.Name ?? "Tu equipo", squad.Id))
            .ToList();
    }
}
