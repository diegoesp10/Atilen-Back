using Atilen.Application.Privacy.Export;
using Atilen.Domain.Passes;
using Microsoft.EntityFrameworkCore;

namespace Atilen.Infrastructure.Privacy;

// El dinero y los pases: la licencia propia con sus pagos, los pases dados, canjeados, pedidos y comprados, y los cobros
// del saldo del club. Nunca el código de un pase ni los datos de la tarjeta, que Atilen no guarda.
internal sealed partial class PersonalDataReports
{
    private sealed record PassesSection(
        List<Func<PersonalDataLabels, ExportedPass>> Given,
        List<Func<PersonalDataLabels, ExportedPass>> Redeemed,
        List<Func<PersonalDataLabels, ExportedPassRequest>> Requests,
        List<Func<PersonalDataLabels, ExportedPassPurchase>> Purchases);

    private async Task<ExportedLicense?> LicenseAsync(PersonalDataSubject subject, CancellationToken cancellationToken)
    {
        var licenses = db.AccountLicenses.AsNoTracking();
        licenses = subject switch
        {
            { PlayerId: { } playerId } => licenses.Where(l => l.PlayerId == playerId),
            { CoachId: { } coachId } => licenses.Where(l => l.CoachId == coachId),
            { ClubId: { } clubId } => licenses.Where(l => l.ClubId == clubId),
            _ => licenses.Where(_ => false),
        };

        if (await licenses.FirstOrDefaultAsync(cancellationToken) is not { } license) return null;

        var payments = (await db.LicensePayments.AsNoTracking()
                .Where(p => p.LicenseId == license.Id)
                .OrderByDescending(p => p.CreatedAt)
                .ToListAsync(cancellationToken))
            .Select(p => new ExportedPayment(
                p.Kind.ToString(), p.Interval.ToString(), p.Months, p.AmountCents, p.Currency, p.Status.ToString(),
                p.CreatedAt, p.PaidAt, p.FailureReason))
            .ToList();

        return new ExportedLicense(
            license.Holder.ToString(), license.TrialEndsOn, license.PaidUntil, license.Interval?.ToString(), license.AutoRenew,
            license.StaffSeats, license.Teams, license.StoragePacks, license.CreatedAt, payments);
    }

    private async Task<PassesSection> PassesAsync(PersonalDataSubject subject, PersonalDataLabels labels, CancellationToken cancellationToken)
    {
        var passes = db.MatchPasses.AsNoTracking();
        var given = subject switch
        {
            { ClubId: { } clubId } => await passes.Where(p => p.CreatedByClubId == clubId).OrderByDescending(p => p.CreatedAt).ToListAsync(cancellationToken),
            { CoachId: { } coachId } => await passes.Where(p => p.CreatedByCoachId == coachId).OrderByDescending(p => p.CreatedAt).ToListAsync(cancellationToken),
            _ => [],
        };
        var redeemed = await passes
            .Where(p => p.RedeemedByUserId == subject.UserId)
            .OrderByDescending(p => p.RedeemedAt)
            .ToListAsync(cancellationToken);
        var requests = await db.MatchPassRequests.AsNoTracking()
            .Where(r => r.RequesterUserId == subject.UserId)
            .OrderByDescending(r => r.CreatedAt)
            .ToListAsync(cancellationToken);
        var purchases = await db.PassSales.AsNoTracking()
            .Where(s => s.BuyerUserId == subject.UserId)
            .OrderByDescending(s => s.PaidAt)
            .ToListAsync(cancellationToken);

        labels.AddMatches(given.Concat(redeemed).Select(p => p.MatchId)
            .Concat(requests.Select(r => r.MatchId))
            .Concat(purchases.Select(s => s.MatchId)));

        return new PassesSection(
            given.Select(Pass).ToList(),
            redeemed.Select(Pass).ToList(),
            requests.Select(r => (Func<PersonalDataLabels, ExportedPassRequest>)(l => new ExportedPassRequest(
                l.Match(r.MatchId), r.WantsSheet, r.WantsVideo, r.Message, r.Status.ToString(), r.CreatedAt, r.DecidedAt))).ToList(),
            purchases.Select(s => (Func<PersonalDataLabels, ExportedPassPurchase>)(l => new ExportedPassPurchase(
                l.Match(s.MatchId), s.AmountCents, s.Currency, s.PaidAt))).ToList());
    }

    private static Func<PersonalDataLabels, ExportedPass> Pass(MatchPass pass) => l => new ExportedPass(
        l.Match(pass.MatchId), pass.IncludesSheet, pass.IncludesVideo, pass.AllowsDownload, pass.PriceCents, pass.Currency,
        pass.Recipient, pass.ForUserName, pass.RedeemedByName, pass.CreatedAt, pass.ExpiresAt, pass.RedeemedAt, pass.RevokedAt);

    private async Task<List<ExportedPayout>> PayoutsAsync(PersonalDataSubject subject, CancellationToken cancellationToken)
    {
        if (subject.ClubId is not { } clubId) return [];

        return (await db.ClubPayouts.AsNoTracking()
                .Where(p => p.ClubId == clubId)
                .OrderByDescending(p => p.RequestedAt)
                .ToListAsync(cancellationToken))
            .Select(p => new ExportedPayout(
                p.AmountCents, p.Currency, p.Status.ToString(), p.Automatic, p.BankLast4, p.RequestedByName, p.RequestedAt,
                p.PaidAt, p.FailureReason))
            .ToList();
    }
}
