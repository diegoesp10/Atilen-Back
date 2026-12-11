namespace Atilen.Infrastructure.RealData;

internal static class RealDataCopySummary
{
    public static readonly Dictionary<string, string> Labels = new()
    {
        ["SeasonYears"] = "temporadas",
        ["Territories"] = "ámbitos",
        ["Competitions"] = "ligas",
        ["Seasons"] = "temporadas de liga",
        ["Teams"] = "equipos",
        ["RosterEntries"] = "fichas de plantilla",
        ["Matches"] = "partidos",
        ["Grounds"] = "campos",
        ["Standings"] = "filas de clasificación",
        ["SeasonZones"] = "plazas de liga",
        ["Referees"] = "árbitros",
        ["MatchOfficials"] = "árbitros de partido",
        ["RefereeDesignations"] = "árbitros designados",
        ["OfficialSheets"] = "actas",
        ["OfficialSheetLines"] = "líneas de acta",
        ["OfficialSheetEvents"] = "sucesos de acta",
        ["OfficialSheetStaff"] = "cuerpos técnicos de acta",
        ["CommitteeResolutions"] = "resoluciones del comité",
        ["CommitteeSanctions"] = "sanciones del comité",
        ["MatchInjuryMentions"] = "lesiones de las crónicas",
    };

    public static IEnumerable<string> SquadLabels(Atilen.Application.Squads.SquadReconciliationResult result)
    {
        if (result.MergedPlayers > 0)
            yield return result.MergedPlayers == 1 ? "1 jugador repetido juntado" : $"{result.MergedPlayers} jugadores repetidos juntados";
        if (result.CompletedPositions > 0)
            yield return result.CompletedPositions == 1 ? "1 jugador con posición de la federación" : $"{result.CompletedPositions} jugadores con posición de la federación";
        if (result.OfficialRatings > 0)
            yield return result.OfficialRatings == 1 ? "1 nota con los goles encajados en el campo" : $"{result.OfficialRatings} notas con los goles encajados en el campo";
        if (result.ResultRatings > 0)
            yield return result.ResultRatings == 1 ? "1 nota con el resultado que faltaba" : $"{result.ResultRatings} notas con el resultado que faltaba";
    }

    public static string Join(IReadOnlyList<string> parts) =>
        parts.Count == 1 ? parts[0] : $"{string.Join(", ", parts.Take(parts.Count - 1))} y {parts[^1]}";
}
