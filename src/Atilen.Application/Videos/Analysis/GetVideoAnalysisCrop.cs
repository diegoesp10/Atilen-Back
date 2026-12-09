using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Videos;

namespace Atilen.Application.Videos.Analysis;

public sealed record GetVideoAnalysisCropQuery(Guid SquadId, Guid MatchId, int Tracklet, Guid? VideoId) : IQuery<VideoAnalysisCropDto>;

internal sealed class GetVideoAnalysisCropHandler(VideoAnalysisReader reader, IMatchVideoAnalysisStore analyses) : IQueryHandler<GetVideoAnalysisCropQuery, VideoAnalysisCropDto>
{
    public async Task<VideoAnalysisCropDto> Handle(GetVideoAnalysisCropQuery query, CancellationToken cancellationToken)
    {
        var scope = await reader.ScopeAsync(query.SquadId, query.MatchId, managersOnly: false, cancellationToken);
        var video = query.VideoId is { } videoId ? scope.Videos.FirstOrDefault(v => v.Id == videoId) : scope.Videos.Count > 0 ? scope.Videos[0] : null;
        if (video is null || !scope.Analyses.TryGetValue(video.Id, out var analysis) || analysis.Status != VideoAnalysisStatus.Ready)
            throw new NotFoundException(ErrorCode.VideoAnalysisCropNotFound, query.Tracklet);

        var content = await analyses.GetCropAsync(analysis.Id, query.Tracklet, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.VideoAnalysisCropNotFound, query.Tracklet);
        return new VideoAnalysisCropDto(content, "image/jpeg");
    }
}
