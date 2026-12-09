using Atilen.Application.Abstractions.Messaging;

namespace Atilen.Application.Licensing;

public sealed record ResumeLicenseRenewalCommand : ICommand<ClubLicenseDto>;

internal sealed class ResumeLicenseRenewalHandler(LicenseAccounts accounts, LicenseSubscriptions subscriptions, LicenseDescriber describer)
    : ICommandHandler<ResumeLicenseRenewalCommand, ClubLicenseDto>
{
    public async Task<ClubLicenseDto> Handle(ResumeLicenseRenewalCommand command, CancellationToken cancellationToken)
    {
        var (club, license) = await accounts.CurrentClubAsync(cancellationToken);
        await describer.EnsureStaffFitsAsync(club, license.StaffSeats, cancellationToken);
        await subscriptions.ResumeRenewalAsync(license, cancellationToken);
        return await describer.DescribeAsync(license, cancellationToken);
    }
}
