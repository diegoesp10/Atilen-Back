using Atilen.Application.Audit;
using Atilen.Application.Common;
using Atilen.Domain.Audit;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Licensing;

namespace Atilen.Application.Licensing;

// Lo que hacen igual la licencia de club y la individual: abrir el pago de la suscripción y cambiar, cancelar o
// reactivar su renovación (con su aviso en la campanita si toca).
internal sealed class LicenseSubscriptions(
    ILicenseStore licenses,
    ILicensePaymentGateway gateway,
    LicenseDescriber describer,
    ILicensingCatalog catalog,
    Alerts.LicenseAlertSync alertSync,
    IAuditLog audit,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    // staffSeats y teams: los técnicos y los equipos que se pagan aparte de la licencia de club (0 en la individual).
    public async Task<LicenseCheckoutDto> BeginCheckoutAsync(
        AccountLicense license, BillingInterval interval, int staffSeats, int teams, CancellationToken cancellationToken)
    {
        var today = SquadAccess.Today(clock);
        if (license.IsRenewing && license.IsActiveOn(today))
            throw new ConflictException(ErrorCode.LicenseSubscriptionActive);
        var o = await catalog.GetAsync(cancellationToken);

        // Lo que queda de prueba o de un periodo ya pagado no se pierde: el primer cobro llega al acabarse. Las
        // ampliaciones de espacio ya pagadas pasan a la suscripción nueva.
        var deferUntil = license.IsActiveOn(today) ? license.ValidUntil : (DateOnly?)null;
        var addOns = new LicenseAddOns(staffSeats, teams, license.StoragePacksToCarry(today));
        var periodPrice = o.SubscriptionPriceCents(license.Item, interval, addOns);
        var request = new CheckoutRequest(
            license.Id, license.Holder, license.HolderId, await describer.HolderNameAsync(license, cancellationToken), license.Item,
            interval, addOns, periodPrice, o.Currency, deferUntil, license.CustomerRef);

        var session = await gateway.BeginCheckoutAsync(request, cancellationToken);
        var payment = LicensePayment.Begin(
            license, LicensePaymentKind.Subscription, interval, addOns, deferUntil is null ? periodPrice : 0,
            periodPrice, o.Currency, gateway.Provider, session.SessionId, clock.GetUtcNow());
        licenses.AddPayment(payment);
        var first = deferUntil is { } until ? $"; el primer cobro, al acabar lo que ya tiene ({until:dd/MM/yyyy})" : "";
        await audit.RecordAsync(
            AuditAction.LicenseCheckoutStarted,
            $"Licencia {LicenseTexts.Plan(license, addOns, interval)}: {LicenseTexts.Money(periodPrice, o.Currency)} cada periodo{first}",
            license.ClubId, $"Licencia {license.Id}, pago {session.SessionId}", cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return await describer.DescribeAsync(payment, license, session.Url, cancellationToken);
    }

    public async Task ChangeRenewalAsync(AccountLicense license, BillingInterval interval, CancellationToken cancellationToken)
    {
        license.ChangeRenewal(interval, SquadAccess.Today(clock), clock.GetUtcNow());
        if (license.SubscriptionRef is { } subscription)
            await gateway.ChangeRenewalAsync(subscription, license.Item, interval, license.RenewalAddOns, cancellationToken);
        await audit.RecordAsync(
            AuditAction.LicenseRenewalChanged, $"La licencia {LicenseTexts.Plan(license, license.RenewalAddOns, interval)} se renovará así",
            license.ClubId, $"Licencia {license.Id}", cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task CancelRenewalAsync(AccountLicense license, CancellationToken cancellationToken)
    {
        license.CancelRenewal(clock.GetUtcNow());
        if (license.SubscriptionRef is { } subscription)
            await gateway.CancelRenewalAsync(subscription, cancellationToken);
        // Si ya está dentro del plazo de aviso, lo ve enseguida en su campanita.
        await alertSync.SyncAsync(license, null, cancellationToken);
        await audit.RecordAsync(
            AuditAction.LicenseRenewalCancelled, $"La licencia deja de renovarse: vale hasta el {license.ValidUntil:dd/MM/yyyy}",
            license.ClubId, $"Licencia {license.Id}", cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task ResumeRenewalAsync(AccountLicense license, CancellationToken cancellationToken)
    {
        license.ResumeRenewal(SquadAccess.Today(clock), clock.GetUtcNow());
        if (license.SubscriptionRef is { } subscription)
            await gateway.ResumeRenewalAsync(subscription, cancellationToken);
        // Vuelve a renovarse: los avisos de caducidad ya no aplican.
        await alertSync.SyncAsync(license, null, cancellationToken);
        await audit.RecordAsync(AuditAction.LicenseRenewalResumed, "La licencia vuelve a renovarse", license.ClubId, $"Licencia {license.Id}", cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
