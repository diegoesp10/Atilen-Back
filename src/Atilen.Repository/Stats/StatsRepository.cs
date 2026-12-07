using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Stats;
using Atilen.Application.Stats.GetLeagueTable;
using Atilen.Application.Stats.Predictions;
using Atilen.Application.Stats.PreviewAccuracy;

namespace Atilen.Repository.Stats;

internal sealed class StatsRepository(
    IQueryHandler<GetLeagueTableQuery, LeagueTableDto> getLeagueTable,
    IQueryHandler<GetLeaguePredictionQuery, LeaguePredictionDto> getPrediction,
    IQueryHandler<GetLeaguePredictionEvolutionQuery, LeaguePredictionEvolutionDto> getEvolution,
    IQueryHandler<GetPreviewAccuracyQuery, PreviewAccuracyDto> getPreviewAccuracy) : IStatsRepository
{
    public Task<LeagueTableDto> GetLeagueTableAsync(Guid? competitionId, CancellationToken cancellationToken = default) =>
        getLeagueTable.Handle(new GetLeagueTableQuery(competitionId), cancellationToken);

    public Task<LeaguePredictionDto> GetPredictionAsync(Guid competitionId, int? matchday, CancellationToken cancellationToken = default) =>
        getPrediction.Handle(new GetLeaguePredictionQuery(competitionId, matchday), cancellationToken);

    public Task<LeaguePredictionEvolutionDto> GetPredictionEvolutionAsync(Guid competitionId, CancellationToken cancellationToken = default) =>
        getEvolution.Handle(new GetLeaguePredictionEvolutionQuery(competitionId), cancellationToken);

    public Task<PreviewAccuracyDto> GetPreviewAccuracyAsync(Guid? competitionId, int? matchday, IReadOnlyList<Guid>? teamIds, CancellationToken cancellationToken = default) =>
        getPreviewAccuracy.Handle(new GetPreviewAccuracyQuery(competitionId, matchday, teamIds), cancellationToken);
}
