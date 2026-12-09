using Atilen.Application.Common;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Licensing;

namespace Atilen.Application.Licensing;

// Alta de una suscripción cuando la pasarela confirma el pago: desde la vuelta a la página de pago o desde el webhook,
// lo que llegue antes (la otra vía ya no cambia nada).
internal sealed class LicenseCheckoutCompletion(
    ILicenseStore licenses,
    IClubStore clubs,
    ILicensePaymentGateway gateway,
    Alerts.LicenseAlertSync alertSync,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    public async Task<AccountLicense> CompleteAsync(LicensePayment payment, CancellationToken cancellationToken)
    {
        var license = await licenses.GetByIdAsync(payment.LicenseId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.LicenseNotFound, payment.LicenseId);
        if (payment.IsPaid) return license;

        var result = await gateway.GetCheckoutAsync(payment.SessionId, cancellationToken);
        if (!result.Completed)
            throw new ConflictException(ErrorCode.LicensePaymentNotConfirmed);

        var now = clock.GetUtcNow();
        var today = SquadAccess.Today(clock);
        license.Subscribe(payment.Interval, payment.AddOns, gateway.Provider, result.SubscriptionRef, result.CustomerRef, now);
        // Sin las ampliaciones pagadas (la licencia había caducado), cada equipo se queda con lo que incluye.
        if (license.ClubId is { } clubId && await clubs.GetByIdAsync(clubId, cancellationToken) is { } club && club.StoragePacks > payment.StoragePacks)
            club.ClearStoragePacks();
        if (payment.AmountCents > 0)
            license.RecordPaidPeriod(result.PeriodEnd ?? license.NextPeriodEnd(payment.Interval, today), now);
        payment.MarkPaid(now);
        await alertSync.SyncAsync(license, null, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return license;
    }
}
