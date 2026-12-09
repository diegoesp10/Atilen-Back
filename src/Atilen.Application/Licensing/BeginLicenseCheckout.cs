using System.ComponentModel;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Licensing;
using FluentValidation;

namespace Atilen.Application.Licensing;

public sealed record BeginLicenseCheckoutCommand(
    [property: Description("Monthly (cada mes) o Yearly (un pago al año).")]
    BillingInterval Interval,
    [property: Description("Licencias de técnico que se contratan ya con la de club (0 = solo el club; se pueden añadir después).")]
    int StaffSeats) : ICommand<LicenseCheckoutDto>;

internal sealed class BeginLicenseCheckoutValidator : AbstractValidator<BeginLicenseCheckoutCommand>
{
    public BeginLicenseCheckoutValidator()
    {
        RuleFor(x => x.Interval).IsInEnum().WithCatalogMessage(ErrorCode.LicensePlanInvalid);
        RuleFor(x => x.StaffSeats).GreaterThanOrEqualTo(0).WithName("Técnicos");
    }
}

internal sealed class BeginLicenseCheckoutHandler(
    LicenseAccounts accounts,
    LicenseSubscriptions subscriptions,
    LicenseDescriber describer,
    ILicensingCatalog catalog) : ICommandHandler<BeginLicenseCheckoutCommand, LicenseCheckoutDto>
{
    public async Task<LicenseCheckoutDto> Handle(BeginLicenseCheckoutCommand command, CancellationToken cancellationToken)
    {
        var (club, license) = await accounts.CurrentClubAsync(cancellationToken);
        (await catalog.GetAsync(cancellationToken)).EnsureStaffSeatsAllowed(command.StaffSeats);
        await describer.EnsureStaffFitsAsync(club, command.StaffSeats, cancellationToken);
        return await subscriptions.BeginCheckoutAsync(license, command.Interval, command.StaffSeats, club.BilledTeams, cancellationToken);
    }
}
