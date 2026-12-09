using Atilen.Application.Abstractions.Messaging;

namespace Atilen.Application.Trainings;

public sealed record GetTrainingCatalogQuery : IQuery<TrainingCatalogDto>;

internal sealed class GetTrainingCatalogHandler : IQueryHandler<GetTrainingCatalogQuery, TrainingCatalogDto>
{
    public Task<TrainingCatalogDto> Handle(GetTrainingCatalogQuery query, CancellationToken cancellationToken) =>
        Task.FromResult(TrainingMapper.Catalog());
}
