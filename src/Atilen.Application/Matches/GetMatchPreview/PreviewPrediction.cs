using Atilen.Domain.Matches;

namespace Atilen.Application.Matches.GetMatchPreview;

// El pronóstico de la previa: las probabilidades del modelo y los motivos que las explican, en frases.
internal static class PreviewPrediction
{
    public const int FormMatches = 5;

    public static PredictionDto Predict(TeamPreviewDto home, TeamPreviewDto away, LeagueAverages league, HeadToHeadDto headToHead, Match match)
    {
        var odds = PreviewModel.Predict(
            new TeamGoals(home.Played, home.GoalsFor, home.GoalsAgainst), new TeamGoals(away.Played, away.GoalsFor, away.GoalsAgainst), league);
        var (homeAttack, homeDefence, awayAttack, awayDefence) = (odds.HomeAttack, odds.HomeDefence, odds.AwayAttack, odds.AwayDefence);

        var reasons = new List<string>();
        var homeName = home.Team.Name;
        var awayName = away.Team.Name;

        if (home.Played > 0 && away.Played > 0)
        {
            reasons.Add(home.PointsPerMatch >= away.PointsPerMatch
                ? $"{homeName} suma {home.PointsPerMatch:0.00} puntos por partido ({Ordinal(home.Position)}) frente a {away.PointsPerMatch:0.00} de {awayName} ({Ordinal(away.Position)})."
                : $"{awayName} suma {away.PointsPerMatch:0.00} puntos por partido ({Ordinal(away.Position)}) frente a {home.PointsPerMatch:0.00} de {homeName} ({Ordinal(home.Position)}).");

            reasons.Add(homeAttack >= awayAttack
                ? $"Ataque: {homeName} marca {home.GoalsForPerMatch:0.00} goles por partido ({Pct(homeAttack)} de la media de la liga) y {awayName} {away.GoalsForPerMatch:0.00}."
                : $"Ataque: {awayName} marca {away.GoalsForPerMatch:0.00} goles por partido ({Pct(awayAttack)} de la media de la liga) y {homeName} {home.GoalsForPerMatch:0.00}.");

            reasons.Add(homeDefence <= awayDefence
                ? $"Defensa: {homeName} encaja {home.GoalsAgainstPerMatch:0.00} por partido y {awayName} {away.GoalsAgainstPerMatch:0.00}."
                : $"Defensa: {awayName} encaja {away.GoalsAgainstPerMatch:0.00} por partido y {homeName} {home.GoalsAgainstPerMatch:0.00}.");
        }

        if (league.HomeWinRate > 0)
            reasons.Add($"En esta liga el local gana el {league.HomeWinRate:P0} de los partidos (media de {league.HomeGoals:0.00} goles el local y {league.AwayGoals:0.00} el visitante).");

        if (home.AtVenue.Played > 0)
            reasons.Add($"{homeName} en casa: {home.AtVenue.Won}V-{home.AtVenue.Drawn}E-{home.AtVenue.Lost}D, {home.AtVenue.GoalsFor}:{home.AtVenue.GoalsAgainst} en goles.");
        if (away.AtVenue.Played > 0)
            reasons.Add($"{awayName} fuera: {away.AtVenue.Won}V-{away.AtVenue.Drawn}E-{away.AtVenue.Lost}D, {away.AtVenue.GoalsFor}:{away.AtVenue.GoalsAgainst} en goles.");

        if (home.Form.Count > 0 || away.Form.Count > 0)
            reasons.Add($"Forma reciente (últimos {FormMatches}): {homeName} {FormLabel(home.Form)} · {awayName} {FormLabel(away.Form)}.");

        if (headToHead.Matches.FirstOrDefault() is { } last)
        {
            var record = headToHead.Played == 1
                ? "un enfrentamiento anterior"
                : $"{headToHead.Played} enfrentamientos anteriores ({homeName} {headToHead.HomeWins} {(headToHead.HomeWins == 1 ? "victoria" : "victorias")}, {headToHead.Draws} {(headToHead.Draws == 1 ? "empate" : "empates")}, {awayName} {headToHead.AwayWins})";
            reasons.Add($"Precedentes: {record}; el último, {(last.SameSeason ? "esta temporada" : last.SeasonLabel)} (jornada {last.Matchday}): {last.HomeTeam.Name} {last.HomeGoals}-{last.AwayGoals} {last.AwayTeam.Name}.");
        }

        var hot = away.InFormPlayers.FirstOrDefault();
        if (hot is not null && hot.Goals > 0)
            reasons.Add($"Peligro rival: {hot.Name} lleva {hot.Goals} goles ({hot.GoalsLastThree} en los tres últimos partidos con acta).");

        return new PredictionDto(
            odds.HomeWin, odds.Draw, odds.AwayWin, odds.ExpectedHomeGoals, odds.ExpectedAwayGoals, odds.MostLikelyScore, reasons, odds.Pick);
    }

    private static string Pct(double strength) => $"{strength:P0}";

    private static string Ordinal(int? position) => position is null ? "sin clasificar" : $"{position}º";

    private static string FormLabel(IReadOnlyList<FormResultDto> form) =>
        form.Count == 0 ? "sin partidos" : string.Concat(form.Select(f => f.Outcome switch { "W" => "V", "D" => "E", _ => "D" })) + $" ({form.Sum(f => f.Outcome switch { "W" => 3, "D" => 1, _ => 0 })} pts)";
}
