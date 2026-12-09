using System.Globalization;
using Atilen.Domain.Common;
using Atilen.Domain.Matches;
using Atilen.Domain.Passes;
using Atilen.Domain.Teams;

namespace Atilen.Application.Passes;

// El libro de movimientos: orden, saldo tras cada línea, desde cuándo hay saldo sin cobrar y los conceptos.
internal static class PassLedger
{
    public const string ReturnPath = "/club/pases?tab=cobros";
    public const string AutomaticRequester = "Cobro automático";

    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

    // A la misma hora van primero las ventas, luego los cobros y luego los devueltos: un cobro rechazado al momento sale y
    // vuelve con la misma hora, y así el saldo tras cada línea nunca cuenta la vuelta antes que la salida.
    public static List<PassTransaction> Ordered(IEnumerable<PassTransaction> rows) =>
        rows.OrderBy(t => t.OccurredAt).ThenBy(t => t.Kind).ThenBy(t => t.Id).ToList();

    // Desde cuándo hay dinero sin cobrar: la última vez que el saldo pasó de cero a positivo y ya no volvió a cero. Un cobro
    // que volvió al saldo no llegó a pagar nada, así que ni su salida ni su vuelta mueven esa fecha.
    public static DateTimeOffset? UnpaidSince(IReadOnlyList<PassTransaction> ordered)
    {
        var returned = ordered.Where(t => t.Kind == PassTransactionKind.PayoutReturned).Select(t => t.PayoutId).OfType<Guid>().ToHashSet();
        var running = 0;
        DateTimeOffset? since = null;
        foreach (var row in ordered)
        {
            if (row.PayoutId is { } payoutId && returned.Contains(payoutId)) continue;
            running += row.ClubCents;
            if (running <= 0) since = null;
            else since ??= row.OccurredAt;
        }
        return running > 0 ? since : null;
    }

    public static string Contents(bool sheet, bool video) =>
        sheet && video ? "acta interna y vídeo" : sheet ? "acta interna" : "vídeo";

    public static string SaleDescription(MatchPass pass, Match? match, IReadOnlyDictionary<Guid, Team> teams)
    {
        var contents = Contents(pass.IncludesSheet, pass.IncludesVideo);
        if (match is null) return $"Pase · {contents}";

        var home = teams.GetValueOrDefault(match.HomeTeamId)?.Name ?? "Local";
        var away = teams.GetValueOrDefault(match.AwayTeamId)?.Name ?? "Visitante";
        var day = SpainTime.Local(match.KickoffAt).ToString("dd-MM-yyyy", Spanish);
        return $"{home} - {away} ({day}) · {contents}";
    }

    public static string Bank(string? last4) => last4 is null ? "la cuenta del club" : $"la cuenta •••• {last4}";

    public static string PayoutDescription(ClubPayout payout) =>
        $"{(payout.Automatic ? "Cobro automático" : "Cobro")} a {Bank(payout.BankLast4)}";

    public static string Money(int cents, string currency) =>
        string.Format(Spanish, "{0:N2} {1}", cents / 100m, currency == "EUR" ? "€" : currency);

    public static DateTimeOffset StartOfDay(DateOnly day)
    {
        var local = day.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(local, SpainTime.Zone.GetUtcOffset(local));
    }
}
