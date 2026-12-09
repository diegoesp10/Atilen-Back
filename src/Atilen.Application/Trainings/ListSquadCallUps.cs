using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Domain.Clubs;
using Atilen.Domain.Matches;
using Atilen.Domain.Squads;
using Atilen.Domain.Trainings;

namespace Atilen.Application.Trainings;

public sealed record ListSquadCallUpsQuery(Guid SquadId) : IQuery<IReadOnlyList<CallUpSummaryDto>>;

internal sealed class ListSquadCallUpsHandler(ICurrentUser currentUser, ISquadStore squads, IClubStore clubs, ICallUpStore callUps, IMatchStore matches, TimeProvider clock)
    : IQueryHandler<ListSquadCallUpsQuery, IReadOnlyList<CallUpSummaryDto>>
{
    public async Task<IReadOnlyList<CallUpSummaryDto>> Handle(ListSquadCallUpsQuery query, CancellationToken cancellationToken)
    {
        var squad = await TrainingAccess.SquadForViewerAsync(squads, clubs, currentUser, query.SquadId, clock, cancellationToken);
        var manager = await TrainingAccess.SeesAllAsync(squad, currentUser, clock, clubs, cancellationToken);
        var viewer = TrainingAccess.ViewerEntry(squad, currentUser);
        var list = await CallUps.VisibleAsync(squad, manager, callUps, cancellationToken);
        var kickoffs = (await matches.GetTeamMatchesAsync(squad.SeasonId, squad.TeamId, cancellationToken)).ToDictionary(m => m.Id, m => m.KickoffAt);

        return CallUps.Summaries(list, squad, viewer, kickoffs);
    }
}
