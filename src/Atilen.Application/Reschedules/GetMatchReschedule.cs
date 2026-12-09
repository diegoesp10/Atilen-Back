using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Matches;

namespace Atilen.Application.Reschedules;

public sealed record GetMatchRescheduleQuery(Guid MatchId) : IQuery<MatchRescheduleViewDto>;

internal sealed class GetMatchRescheduleHandler(IMatchStore matches, RescheduleAccess access, RescheduleView view)
    : IQueryHandler<GetMatchRescheduleQuery, MatchRescheduleViewDto>
{
    public async Task<MatchRescheduleViewDto> Handle(GetMatchRescheduleQuery query, CancellationToken cancellationToken)
    {
        var match = await matches.GetByIdAsync(query.MatchId, cancellationToken) ?? throw new NotFoundException(ErrorCode.MatchNotFound, query.MatchId);
        var team = await access.ViewerTeamAsync(match, null, cancellationToken);
        return await view.BuildAsync(match, team, cancellationToken);
    }
}
