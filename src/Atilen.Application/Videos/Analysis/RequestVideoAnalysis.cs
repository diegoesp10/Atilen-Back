using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Videos;
using FluentValidation;

namespace Atilen.Application.Videos.Analysis;

// Volver a analizar (o analizar por primera vez un vídeo que ya estaba subido). El análisis lo hace el servicio de
// vídeo, que recoge lo que haya en la cola.
public sealed record RequestVideoAnalysisCommand(Guid SquadId, Guid MatchId, Guid? VideoId) : ICommand<MatchVideoAnalysisDto>;

internal sealed class RequestVideoAnalysisValidator : AbstractValidator<RequestVideoAnalysisCommand>
{
    public RequestVideoAnalysisValidator()
    {
        RuleFor(x => x.SquadId).NotEmpty();
        RuleFor(x => x.MatchId).NotEmpty();
    }
}

internal sealed class RequestVideoAnalysisHandler(
    VideoAnalysisReader reader,
    IMatchVideoAnalysisStore analyses,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<RequestVideoAnalysisCommand, MatchVideoAnalysisDto>
{
    public async Task<MatchVideoAnalysisDto> Handle(RequestVideoAnalysisCommand command, CancellationToken cancellationToken)
    {
        var scope = await reader.ScopeAsync(command.SquadId, command.MatchId, managersOnly: true, cancellationToken);
        if (!reader.Enabled)
            throw new ConflictException(ErrorCode.VideoAnalysisDisabled);

        var targets = command.VideoId is { } videoId ? scope.Videos.Where(v => v.Id == videoId).ToList() : scope.Videos;
        if (targets.Count == 0)
            throw command.VideoId is { } missing ? new NotFoundException(ErrorCode.VideoNotFound, missing) : new NotFoundException(ErrorCode.VideoAnalysisNoVideo);

        var now = clock.GetUtcNow();
        var queued = 0;
        var created = new Dictionary<Guid, MatchVideoAnalysis>();
        foreach (var video in targets)
        {
            var analysis = scope.Analyses.GetValueOrDefault(video.Id);
            // Con un solo vídeo se dice por qué no se puede; con varios se analiza lo que se pueda.
            var waiting = !MatchVideoAnalysis.CanAnalyze(video);
            if (waiting || analysis is { IsActive: true })
            {
                if (targets.Count > 1) continue;
                throw new ConflictException(waiting ? ErrorCode.VideoAnalysisVideoNotReady : ErrorCode.VideoAnalysisAlreadyQueued);
            }

            if (analysis is null)
            {
                analysis = MatchVideoAnalysis.Queue(video, now);
                analyses.Add(analysis);
                created[video.Id] = analysis;
            }
            else
            {
                analysis.Restart(video, now);
            }
            queued++;
        }
        if (queued == 0)
            throw new ConflictException(ErrorCode.VideoAnalysisAlreadyQueued);

        // El trabajador de análisis lo recoge la próxima vez que pida trabajo (cada AnalysisWorker:PollSeconds).
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var all = scope.Analyses.Concat(created).ToDictionary(a => a.Key, a => a.Value);
        return await reader.BuildAsync(scope with { Analyses = all }, cancellationToken);
    }
}
