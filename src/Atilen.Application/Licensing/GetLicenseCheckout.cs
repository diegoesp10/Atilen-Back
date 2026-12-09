using Atilen.Application.Abstractions.Messaging;

namespace Atilen.Application.Licensing;

public sealed record GetLicenseCheckoutQuery(string SessionId) : IQuery<LicenseCheckoutDto>;

internal sealed class GetLicenseCheckoutHandler(
    LicenseAccounts accounts,
    ILicensePaymentGateway gateway,
    IPaymentEventInbox inbox,
    LicenseDescriber describer) : IQueryHandler<GetLicenseCheckoutQuery, LicenseCheckoutDto>
{
    public async Task<LicenseCheckoutDto> Handle(GetLicenseCheckoutQuery query, CancellationToken cancellationToken)
    {
        var (payment, license) = await accounts.OwnPaymentAsync(query.SessionId, cancellationToken);
        var dto = await describer.DescribeAsync(payment, license, gateway.Provider == "mock" ? $"/pago/{payment.SessionId}" : string.Empty, cancellationToken);
        // La página de pago enseña cómo avanzan los avisos de la pasarela (el alta, el primer cobro).
        var events = await inbox.ListAsync(20, payment.LicenseId, payment.CreatedAt.AddMinutes(-1), cancellationToken);
        return dto with { Events = events };
    }
}
