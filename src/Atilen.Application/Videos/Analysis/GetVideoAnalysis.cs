using Atilen.Application.Abstractions.Messaging;

namespace Atilen.Application.Videos.Analysis;

public sealed record GetVideoAnalysisQuery(Guid SquadId, Guid MatchId) : IQuery<MatchVideoAnalysisDto>;

internal sealed class GetVideoAnalysisHandler(VideoAnalysisReader reader) : IQueryHandler<GetVideoAnalysisQuery, MatchVideoAnalysisDto>
{
    public async Task<MatchVideoAnalysisDto> Handle(GetVideoAnalysisQuery query, CancellationToken cancellationToken) =>
        await reader.BuildAsync(await reader.ScopeAsync(query.SquadId, query.MatchId, managersOnly: false, cancellationToken), cancellationToken);
}
