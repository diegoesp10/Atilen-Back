using Atilen.Application.Abstractions.Messaging;

namespace Atilen.Application.Licensing;

public sealed record GetClubLicenseQuery : IQuery<ClubLicenseDto>;

internal sealed class GetClubLicenseHandler(LicenseAccounts accounts, LicenseDescriber describer) : IQueryHandler<GetClubLicenseQuery, ClubLicenseDto>
{
    public async Task<ClubLicenseDto> Handle(GetClubLicenseQuery query, CancellationToken cancellationToken)
    {
        var (_, license) = await accounts.CurrentClubAsync(cancellationToken);
        return await describer.DescribeAsync(license, cancellationToken);
    }
}
