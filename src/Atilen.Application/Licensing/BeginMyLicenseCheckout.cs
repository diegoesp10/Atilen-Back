using System.ComponentModel;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Licensing;
using FluentValidation;

namespace Atilen.Application.Licensing;

public sealed record BeginMyLicenseCheckoutCommand(
    [property: Description("Monthly (cada mes) o Yearly (un pago al año).")]
    BillingInterval Interval) : ICommand<LicenseCheckoutDto>;

internal sealed class BeginMyLicenseCheckoutValidator : AbstractValidator<BeginMyLicenseCheckoutCommand>
{
    public BeginMyLicenseCheckoutValidator() => RuleFor(x => x.Interval).IsInEnum().WithCatalogMessage(ErrorCode.LicensePlanInvalid);
}

// Contratar la individual. Al entrenador no le hace falta (ni se le cobra) mientras le cubre la licencia de su club; el
// jugador sí puede, para guardar más jugadas destacadas de las que le cubre su club (decidido por Diego el 06-12-2026).
internal sealed class BeginMyLicenseCheckoutHandler(LicenseAccounts accounts, LicenseSubscriptions subscriptions)
    : ICommandHandler<BeginMyLicenseCheckoutCommand, LicenseCheckoutDto>
{
    public async Task<LicenseCheckoutDto> Handle(BeginMyLicenseCheckoutCommand command, CancellationToken cancellationToken)
    {
        var license = await accounts.CurrentIndividualAsync(cancellationToken);
        if (license.Holder == LicenseHolder.Coach && await accounts.CoveredByClubAsync(cancellationToken))
            throw new ConflictException(ErrorCode.LicenseCoveredByClub);
        return await subscriptions.BeginCheckoutAsync(license, command.Interval, 0, 0, cancellationToken);
    }
}
