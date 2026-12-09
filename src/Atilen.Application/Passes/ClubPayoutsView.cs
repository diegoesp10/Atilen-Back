using Atilen.Domain.Clubs;
using Atilen.Domain.Passes;

namespace Atilen.Application.Passes;

internal static class ClubPayoutsView
{
    public static async Task<ClubPayoutsDto> BuildAsync(
        Club club, IClubPayoutAccountStore accounts, IClubPayoutStore payouts, IPassTransactionStore transactions,
        IClubPayoutProvider provider, PassOptions settings, CancellationToken cancellationToken)
    {
        var account = await accounts.GetByClubAsync(club.Id, cancellationToken);
        var ordered = PassLedger.Ordered(await transactions.GetByClubAsync(club.Id, cancellationToken));
        var list = await payouts.GetByClubAsync(club.Id, cancellationToken);
        var statusOf = list.ToDictionary(p => p.Id, p => p.Status);

        var running = 0;
        var movements = new List<PassMovementDto>(ordered.Count);
        foreach (var row in ordered)
        {
            running += row.ClubCents;
            movements.Add(new PassMovementDto(
                row.Id, row.OccurredAt, row.Kind, row.Description, row.ActorName, row.GrossCents, row.ClubCents, row.PlatformCents,
                running, row.Currency, row.PayoutId is { } payoutId && statusOf.TryGetValue(payoutId, out var status) ? status : null));
        }
        movements.Reverse();

        var balance = running;
        var unpaidSince = PassLedger.UnpaidSince(ordered);

        return new ClubPayoutsDto(
            balance,
            list.Where(p => p.IsOpen).Sum(p => p.AmountCents),
            list.Where(p => p.Status == ClubPayoutStatus.Paid).Sum(p => p.AmountCents),
            ordered.Where(t => t.Kind == PassTransactionKind.Sale).Sum(t => t.ClubCents),
            settings.MinPayoutCents,
            settings.AutoPayoutDays,
            settings.Currency,
            settings.ClubSharePercent,
            unpaidSince?.AddDays(settings.AutoPayoutDays),
            account is null ? null : new PayoutAccountDto(account.Status, account.BankLast4, account.ActivatedAt),
            provider.Simulated,
            list.OrderByDescending(p => p.RequestedAt).Take(50).Select(ToDto).ToList(),
            movements.Take(200).ToList());
    }

    private static ClubPayoutDto ToDto(ClubPayout p) =>
        new(p.Id, p.AmountCents, p.Currency, p.Status, p.Automatic, p.BankLast4, p.RequestedByName, p.RequestedAt, p.ExpectedArrivalAt,
            p.PaidAt, p.FailedAt, p.FailureReason);
}
