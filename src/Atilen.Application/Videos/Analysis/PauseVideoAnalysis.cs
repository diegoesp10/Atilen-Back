using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Videos;
using FluentValidation;

namespace Atilen.Application.Videos.Analysis;

// Pausar (lo que está en cola no se empieza; lo que se está analizando espera donde va, sin perder nada) o reanudar el
// análisis del vídeo indicado o de todos los de la plantilla en el partido. El analizador lo nota en unos segundos.
public sealed record PauseVideoAnalysisCommand(Guid SquadId, Guid MatchId, Guid? VideoId, bool Paused) : ICommand<MatchVideoAnalysisDto>;

internal sealed class PauseVideoAnalysisValidator : AbstractValidator<PauseVideoAnalysisCommand>
{
    public PauseVideoAnalysisValidator()
    {
        RuleFor(x => x.SquadId).NotEmpty();
        RuleFor(x => x.MatchId).NotEmpty();
    }
}

internal sealed class PauseVideoAnalysisHandler(
    VideoAnalysisReader reader,
    IMatchVideoAnalysisStore analyses,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<PauseVideoAnalysisCommand, MatchVideoAnalysisDto>
{
    // El analizador guarda su avance cada pocos segundos en la misma fila: si coincide, se relee y se vuelve a intentar.
    private const int MaxRetries = 3;

    public async Task<MatchVideoAnalysisDto> Handle(PauseVideoAnalysisCommand command, CancellationToken cancellationToken)
    {
        var scope = await reader.ScopeAsync(command.SquadId, command.MatchId, managersOnly: true, cancellationToken);
        if (command.VideoId is { } videoId && scope.Videos.All(v => v.Id != videoId))
            throw new NotFoundException(ErrorCode.VideoNotFound, videoId);

        var targets = scope.Analyses.Values
            .Where(a => command.VideoId is null || a.VideoId == command.VideoId)
            .ToList();
        for (var attempt = 0; ; attempt++)
        {
            var now = clock.GetUtcNow();
            var changed = targets
                .Where(a => command.Paused ? a.Status is VideoAnalysisStatus.Pending or VideoAnalysisStatus.Running : a.Status == VideoAnalysisStatus.Paused)
                .ToList();
            if (changed.Count == 0)
                throw new DomainException(command.Paused ? ErrorCode.VideoAnalysisNotPausable : ErrorCode.VideoAnalysisNotPaused);

            foreach (var analysis in changed)
            {
                if (command.Paused) analysis.Pause(now);
                else analysis.Resume(now);
            }
            try
            {
                await unitOfWork.SaveChangesAsync(cancellationToken);
                break;
            }
            catch (ConcurrentChangeException) when (attempt < MaxRetries)
            {
                foreach (var analysis in targets) await analyses.DiscardChangesAsync(analysis, cancellationToken);
            }
        }

        return await reader.BuildAsync(scope, cancellationToken);
    }
}
