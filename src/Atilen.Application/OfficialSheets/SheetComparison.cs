using Atilen.Application.Squads;
using Atilen.Domain.Matches;
using Atilen.Domain.OfficialSheets;
using Atilen.Domain.Performances;
using Atilen.Domain.Squads;

namespace Atilen.Application.OfficialSheets;

// Un jugador en el comparador: su línea del acta interna, la del acta oficial con la que se ha emparejado y en qué no
// coinciden.
internal sealed record SheetComparisonRow(
    SquadPlayer Player, PlayerMatchPerformance? Coach, OfficialSheetLine? Official, IReadOnlyList<SheetDifferenceDto> Differences);

// El acta interna de una plantilla frente al acta oficial cerrada del partido, jugador a jugador. La usan el comparador y
// el aviso de que ha llegado el acta oficial.
internal sealed record SheetComparison(IReadOnlyList<SheetComparisonRow> Rows, IReadOnlyList<OfficialSheetLine> Unmatched, int OfficialLines, int Matched)
{
    public int RowsWithDifferences => Rows.Count(r => r.Differences.Count > 0);

    // Cada dato que no coincide y cada convocado de la federación que jugó sin ficha en la plantilla.
    public int Differences => Rows.Sum(r => r.Differences.Count) + Unmatched.Count(l => l.Played);

    // sheet: el acta oficial cerrada; sin ella no hay nada que comparar y solo salen las líneas del acta interna.
    public static SheetComparison Of(Squad squad, Match match, OfficialMatchSheet? sheet, IReadOnlyDictionary<Guid, PlayerMatchPerformance> recorded)
    {
        var side = match.IsHome(squad.TeamId) ? MatchSide.Home : MatchSide.Away;
        var officialLines = sheet?.LinesOf(side).ToList() ?? [];
        var candidates = squad.Players.Where(p => p.WasMemberAt(match.KickoffAt) || recorded.ContainsKey(p.Id)).ToList();
        var matched = SheetMatcher.Match(candidates, officialLines);

        var rows = SquadMapper.Ordered(candidates)
            .Select(p =>
            {
                recorded.TryGetValue(p.Id, out var coach);
                matched.TryGetValue(p.Id, out var line);
                // Sin acta oficial no hay nada que comparar; sin línea en ninguna de las dos, tampoco.
                IReadOnlyList<SheetDifferenceDto> differences = sheet is null || (coach is null && line is null) ? [] : SheetMatcher.Differences(coach, line);
                return new SheetComparisonRow(p, coach, line, differences);
            })
            .ToList();

        var matchedLineIds = matched.Values.Select(l => l.Id).ToHashSet();
        var unmatched = officialLines
            .Where(l => !matchedLineIds.Contains(l.Id))
            .OrderBy(l => l.ShirtNumber ?? int.MaxValue)
            .ToList();

        return new SheetComparison(rows, unmatched, officialLines.Count, matched.Count);
    }
}
