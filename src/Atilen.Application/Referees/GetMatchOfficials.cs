using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Matches;

namespace Atilen.Application.Referees;

public sealed record GetMatchOfficialsQuery(Guid MatchId) : IQuery<MatchOfficialsDto>;

internal sealed class GetMatchOfficialsHandler(IMatchStore matches, MatchOfficialsBuilder builder)
    : IQueryHandler<GetMatchOfficialsQuery, MatchOfficialsDto>
{
    public async Task<MatchOfficialsDto> Handle(GetMatchOfficialsQuery query, CancellationToken cancellationToken)
    {
        var match = await matches.GetByIdAsync(query.MatchId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.MatchNotFound, query.MatchId);
        return await builder.BuildAsync(match, null, cancellationToken);
    }
}
