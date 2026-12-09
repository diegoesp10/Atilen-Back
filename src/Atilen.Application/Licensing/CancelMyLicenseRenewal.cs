using Atilen.Application.Abstractions.Messaging;

namespace Atilen.Application.Licensing;

public sealed record CancelMyLicenseRenewalCommand : ICommand<IndividualLicenseDto>;

internal sealed class CancelMyLicenseRenewalHandler(LicenseAccounts accounts, LicenseSubscriptions subscriptions, LicenseDescriber describer)
    : ICommandHandler<CancelMyLicenseRenewalCommand, IndividualLicenseDto>
{
    public async Task<IndividualLicenseDto> Handle(CancelMyLicenseRenewalCommand command, CancellationToken cancellationToken)
    {
        var license = await accounts.CurrentIndividualAsync(cancellationToken);
        await subscriptions.CancelRenewalAsync(license, cancellationToken);
        return await describer.DescribeIndividualAsync(license, await accounts.CoveredByClubAsync(cancellationToken), cancellationToken);
    }
}
