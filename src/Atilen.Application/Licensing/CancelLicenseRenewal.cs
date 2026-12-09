using Atilen.Application.Abstractions.Messaging;

namespace Atilen.Application.Licensing;

public sealed record CancelLicenseRenewalCommand : ICommand<ClubLicenseDto>;

internal sealed class CancelLicenseRenewalHandler(LicenseAccounts accounts, LicenseSubscriptions subscriptions, LicenseDescriber describer)
    : ICommandHandler<CancelLicenseRenewalCommand, ClubLicenseDto>
{
    public async Task<ClubLicenseDto> Handle(CancelLicenseRenewalCommand command, CancellationToken cancellationToken)
    {
        var (_, license) = await accounts.CurrentClubAsync(cancellationToken);
        await subscriptions.CancelRenewalAsync(license, cancellationToken);
        return await describer.DescribeAsync(license, cancellationToken);
    }
}
