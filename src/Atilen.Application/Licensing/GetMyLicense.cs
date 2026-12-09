using Atilen.Application.Abstractions.Messaging;

namespace Atilen.Application.Licensing;

public sealed record GetMyLicenseQuery : IQuery<IndividualLicenseDto>;

// Licencia individual del jugador o del entrenador que pregunta (la crea con su prueba si aún no la tenía).
internal sealed class GetMyLicenseHandler(LicenseAccounts accounts, LicenseDescriber describer) : IQueryHandler<GetMyLicenseQuery, IndividualLicenseDto>
{
    public async Task<IndividualLicenseDto> Handle(GetMyLicenseQuery query, CancellationToken cancellationToken)
    {
        var license = await accounts.CurrentIndividualAsync(cancellationToken);
        return await describer.DescribeIndividualAsync(license, await accounts.CoveredByClubAsync(cancellationToken), cancellationToken);
    }
}
