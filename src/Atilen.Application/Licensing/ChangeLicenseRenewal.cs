using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Licensing;
using FluentValidation;

namespace Atilen.Application.Licensing;

public sealed record ChangeLicenseRenewalCommand(BillingInterval Interval) : ICommand<ClubLicenseDto>;

internal sealed class ChangeLicenseRenewalValidator : AbstractValidator<ChangeLicenseRenewalCommand>
{
    public ChangeLicenseRenewalValidator() => RuleFor(x => x.Interval).IsInEnum().WithCatalogMessage(ErrorCode.LicensePlanInvalid);
}

internal sealed class ChangeLicenseRenewalHandler(LicenseAccounts accounts, LicenseSubscriptions subscriptions, LicenseDescriber describer)
    : ICommandHandler<ChangeLicenseRenewalCommand, ClubLicenseDto>
{
    public async Task<ClubLicenseDto> Handle(ChangeLicenseRenewalCommand command, CancellationToken cancellationToken)
    {
        var (_, license) = await accounts.CurrentClubAsync(cancellationToken);
        await subscriptions.ChangeRenewalAsync(license, command.Interval, cancellationToken);
        return await describer.DescribeAsync(license, cancellationToken);
    }
}
