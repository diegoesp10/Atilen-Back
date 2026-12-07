using Atilen.Application.Stats;
using Atilen.Application.Stats.Predictions;
using Atilen.Application.Stats.PreviewAccuracy;

namespace Atilen.Repository.Stats;

public interface IStatsRepository
{
    Task<LeagueTableDto> GetLeagueTableAsync(Guid? competitionId, CancellationToken cancellationToken = default);
    Task<LeaguePredictionDto> GetPredictionAsync(Guid competitionId, int? matchday, CancellationToken cancellationToken = default);
    Task<LeaguePredictionEvolutionDto> GetPredictionEvolutionAsync(Guid competitionId, CancellationToken cancellationToken = default);
    Task<PreviewAccuracyDto> GetPreviewAccuracyAsync(Guid? competitionId, int? matchday, IReadOnlyList<Guid>? teamIds, CancellationToken cancellationToken = default);
}
