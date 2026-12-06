using Atilen.Domain.Matches;

namespace Atilen.Application.Matches.GetMatchPreview;

// Un partido jugado con la previa que se vio antes de empezar y cómo acabó.
internal sealed record PreviewCheck(
    Guid MatchId,
    int Matchday,
    DateTimeOffset KickoffAt,
    Guid HomeTeamId,
    Guid AwayTeamId,
    int HomeGoals,
    int AwayGoals,
    PreviewOdds Odds)
{
    public PreviewPick Result => HomeGoals > AwayGoals ? PreviewPick.Home : HomeGoals == AwayGoals ? PreviewPick.Draw : PreviewPick.Away;

    // Acierta si el resultado (victoria local, empate o victoria visitante) es el que la previa daba por más probable.
    public bool Hit => Odds.Pick == Result;

    public bool ExactScore => Odds.MostLikelyScore == $"{HomeGoals}-{AwayGoals}";
}

internal static class PreviewChecks
{
    // La previa de cada partido jugado de una temporada, la misma que se ve en el partido: solo con lo jugado antes de su
    // inicio. Los partidos que empiezan a la misma hora no se cuentan entre sí. Con la temporada ordenada por fecha, se
    // acumula de una pasada en vez de rehacer la tabla para cada partido.
    public static IReadOnlyList<PreviewCheck> Of(IEnumerable<Match> seasonMatches)
    {
        var played = seasonMatches
            .Where(m => m.Status == MatchStatus.Played && m.Score is not null)
            .OrderBy(m => m.KickoffAt)
            .ThenBy(m => m.Id)
            .ToList();

        var teams = new Dictionary<Guid, TeamGoals>();
        int matches = 0, homeGoals = 0, awayGoals = 0, homeWins = 0;
        var checks = new List<PreviewCheck>(played.Count);

        foreach (var sameKickoff in played.GroupBy(m => m.KickoffAt))
        {
            var league = LeagueAverages.Of(matches, homeGoals, awayGoals, homeWins);
            foreach (var m in sameKickoff)
            {
                var odds = PreviewModel.Predict(teams.GetValueOrDefault(m.HomeTeamId), teams.GetValueOrDefault(m.AwayTeamId), league);
                checks.Add(new PreviewCheck(m.Id, m.Matchday, m.KickoffAt, m.HomeTeamId, m.AwayTeamId, m.Score!.Home, m.Score.Away, odds));
            }

            foreach (var m in sameKickoff)
            {
                var (home, away) = (m.Score!.Home, m.Score.Away);
                teams[m.HomeTeamId] = Add(teams.GetValueOrDefault(m.HomeTeamId), home, away);
                teams[m.AwayTeamId] = Add(teams.GetValueOrDefault(m.AwayTeamId), away, home);
                matches++;
                homeGoals += home;
                awayGoals += away;
                homeWins += home > away ? 1 : 0;
            }
        }

        return checks;
    }

    private static TeamGoals Add(TeamGoals team, int goalsFor, int goalsAgainst) =>
        new(team.Played + 1, team.GoalsFor + goalsFor, team.GoalsAgainst + goalsAgainst);
}
