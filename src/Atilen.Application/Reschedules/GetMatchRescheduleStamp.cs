using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Matches;
using Atilen.Domain.Reschedules;

namespace Atilen.Application.Reschedules;

public sealed record GetMatchRescheduleStampQuery(Guid MatchId) : IQuery<RescheduleStampDto>;

internal sealed class GetMatchRescheduleStampHandler(IMatchStore matches, IMatchRescheduleStore reschedules, RescheduleAccess access, TimeProvider clock)
    : IQueryHandler<GetMatchRescheduleStampQuery, RescheduleStampDto>
{
    public async Task<RescheduleStampDto> Handle(GetMatchRescheduleStampQuery query, CancellationToken cancellationToken)
    {
        var match = await matches.GetByIdAsync(query.MatchId, cancellationToken) ?? throw new NotFoundException(ErrorCode.MatchNotFound, query.MatchId);
        await access.ViewerTeamAsync(match, null, cancellationToken);
        var (count, entries, last) = await reschedules.GetStampAsync(match.Id, cancellationToken);
        return new RescheduleStampDto(RescheduleView.StampOf(match, count, entries, last, clock.GetUtcNow()));
    }
}
