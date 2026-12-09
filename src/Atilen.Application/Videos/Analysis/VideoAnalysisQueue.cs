using Atilen.Application.Abstractions.Videos;
using Atilen.Domain.Common;
using Atilen.Domain.Videos;
using Microsoft.Extensions.Options;

namespace Atilen.Application.Videos.Analysis;

// Pone en la cola de análisis un vídeo cuyo archivo ya no va a cambiar. Lo llama el compresor al terminar; el trabajador
// de análisis lo recoge la próxima vez que pida trabajo.
public sealed class VideoAnalysisQueue(
    IMatchVideoAnalysisStore analyses,
    IOptions<VideoAnalysisOptions> options,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    // true si el vídeo ha entrado en la cola (false si el análisis está desactivado o ya tenía uno).
    public async Task<bool> EnqueueAsync(MatchVideo video, CancellationToken cancellationToken)
    {
        if (!options.Value.Enabled || !MatchVideoAnalysis.CanAnalyze(video)) return false;
        if (await analyses.GetByVideoAsync(video.Id, cancellationToken) is not null) return false;

        analyses.Add(MatchVideoAnalysis.Queue(video, clock.GetUtcNow()));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return true;
    }
}
