using Atilen.Application.OfficialSheets;
using Atilen.Domain.OfficialSheets;
using Atilen.Domain.Referees;

namespace Atilen.Infrastructure.OfficialSheets;

internal static class SheetDownloadSummary
{
    public static (string Status, string? Detail) Describe(OfficialSheetDto sheet)
    {
        if (sheet.Status == OfficialSheetAvailability.Pending && sheet.Message is null)
            return (SheetDownloadStatus.Missing, "Ya se comprobó hace menos de un día y aún no estaba publicada");
        if (sheet.Status == OfficialSheetAvailability.Pending && sheet.Message?.StartsWith("No se ha podido", StringComparison.Ordinal) == true)
            return (SheetDownloadStatus.Failed, sheet.Message);
        // Sin cerrar: las alineaciones ya están, y se vuelve a pedir sola cada 6 horas hasta que el árbitro la cierra (una
        // nueva petición de la administración también la vuelve a poner en cola).
        if (sheet.Status == OfficialSheetAvailability.Provisional)
            return (SheetDownloadStatus.Provisional, SheetDownloadStatus.ProvisionalDetail);
        if (sheet.Status != OfficialSheetAvailability.Available)
            return (SheetDownloadStatus.Missing, sheet.Message ?? "La federación aún no la ha publicado");

        var players = (sheet.Home?.Starters.Count ?? 0) + (sheet.Home?.Bench.Count ?? 0) + (sheet.Away?.Starters.Count ?? 0) + (sheet.Away?.Bench.Count ?? 0);
        var goals = sheet.Events.Count(e => e.Type is OfficialEventType.Goal or OfficialEventType.PenaltyGoal or OfficialEventType.OwnGoal);
        var cards = sheet.Events.Count(e => e.Type is OfficialEventType.YellowCard or OfficialEventType.SecondYellow or OfficialEventType.RedCard);
        List<string> parts = [$"{players} jugadores"];
        if (goals > 0) parts.Add(goals == 1 ? "1 gol" : $"{goals} goles");
        if (cards > 0) parts.Add(cards == 1 ? "1 tarjeta" : $"{cards} tarjetas");
        if (sheet.Referees?.Officials.FirstOrDefault(o => o.Role == OfficialRole.Referee) is { } referee) parts.Add($"árbitro {referee.Name}");
        return (SheetDownloadStatus.Done, string.Join(" · ", parts));
    }
}
