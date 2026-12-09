using Atilen.Application.Abstractions.Messaging;

namespace Atilen.Application.Licensing;

public sealed record ResumeMyLicenseRenewalCommand : ICommand<IndividualLicenseDto>;

internal sealed class ResumeMyLicenseRenewalHandler(LicenseAccounts accounts, LicenseSubscriptions subscriptions, LicenseDescriber describer)
    : ICommandHandler<ResumeMyLicenseRenewalCommand, IndividualLicenseDto>
{
    public async Task<IndividualLicenseDto> Handle(ResumeMyLicenseRenewalCommand command, CancellationToken cancellationToken)
    {
        var license = await accounts.CurrentIndividualAsync(cancellationToken);
        await subscriptions.ResumeRenewalAsync(license, cancellationToken);
        return await describer.DescribeIndividualAsync(license, await accounts.CoveredByClubAsync(cancellationToken), cancellationToken);
    }
}
