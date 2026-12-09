using Atilen.Application.Abstractions.Messaging;

namespace Atilen.Application.Licensing;

public sealed record GetLicensingCatalogQuery : IQuery<LicensingCatalogDto>;

internal sealed class GetLicensingCatalogHandler(LicenseDescriber describer) : IQueryHandler<GetLicensingCatalogQuery, LicensingCatalogDto>
{
    public Task<LicensingCatalogDto> Handle(GetLicensingCatalogQuery query, CancellationToken cancellationToken) =>
        describer.CatalogAsync(cancellationToken);
}
