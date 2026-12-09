using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Licensing;
using FluentValidation;

namespace Atilen.Application.Licensing;

public sealed record ChangeMyLicenseRenewalCommand(BillingInterval Interval) : ICommand<IndividualLicenseDto>;

internal sealed class ChangeMyLicenseRenewalValidator : AbstractValidator<ChangeMyLicenseRenewalCommand>
{
    public ChangeMyLicenseRenewalValidator() => RuleFor(x => x.Interval).IsInEnum().WithCatalogMessage(ErrorCode.LicensePlanInvalid);
}

internal sealed class ChangeMyLicenseRenewalHandler(LicenseAccounts accounts, LicenseSubscriptions subscriptions, LicenseDescriber describer)
    : ICommandHandler<ChangeMyLicenseRenewalCommand, IndividualLicenseDto>
{
    public async Task<IndividualLicenseDto> Handle(ChangeMyLicenseRenewalCommand command, CancellationToken cancellationToken)
    {
        var license = await accounts.CurrentIndividualAsync(cancellationToken);
        await subscriptions.ChangeRenewalAsync(license, command.Interval, cancellationToken);
        return await describer.DescribeIndividualAsync(license, await accounts.CoveredByClubAsync(cancellationToken), cancellationToken);
    }
}
