using Atilen.Domain.Matches;

namespace Atilen.Application.Matches.GetMatchPreview;

// Lo que la previa sabe de un equipo antes del partido: partidos jugados y goles a favor y en contra.
internal readonly record struct TeamGoals(int Played, int GoalsFor, int GoalsAgainst);

public enum PreviewPick
{
    Home,
    Draw,
    Away,
}

internal sealed record PreviewOdds(
    double HomeWin,
    double Draw,
    double AwayWin,
    double ExpectedHomeGoals,
    double ExpectedAwayGoals,
    string MostLikelyScore,
    double HomeAttack,
    double HomeDefence,
    double AwayAttack,
    double AwayDefence)
{
    // El resultado que da la previa: el más probable. A igualdad, el local antes que el visitante y este antes que el empate.
    public PreviewPick Pick => HomeWin >= Draw && HomeWin >= AwayWin ? PreviewPick.Home : AwayWin >= Draw ? PreviewPick.Away : PreviewPick.Draw;

    public double PickProbability => Pick switch
    {
        PreviewPick.Home => HomeWin,
        PreviewPick.Away => AwayWin,
        _ => Draw,
    };
}

// Las probabilidades de la previa. Las usan la previa de cada partido y la cuenta de sus aciertos: tienen que ser las mismas.
internal static class PreviewModel
{
    private const int MaxGoals = 8;

    // Con pocos partidos la fuerza se acerca a la de un equipo medio (como si llevara TeamPriorMatches partidos de media):
    // sin jugar es un equipo medio y tras una goleada en la jornada 1 no pasa a ser el triple de bueno.
    private const double TeamPriorMatches = 3;

    public static PreviewOdds Predict(TeamGoals home, TeamGoals away, LeagueAverages league)
    {
        // Fuerzas relativas a la media de la liga (1 = un equipo medio); sin partidos, equipo medio.
        var homeAttack = Strength(Rate(home.GoalsFor, home.Played), home.Played, league.GoalsPerTeamMatch);
        var homeDefence = Strength(Rate(home.GoalsAgainst, home.Played), home.Played, league.GoalsPerTeamMatch);
        var awayAttack = Strength(Rate(away.GoalsFor, away.Played), away.Played, league.GoalsPerTeamMatch);
        var awayDefence = Strength(Rate(away.GoalsAgainst, away.Played), away.Played, league.GoalsPerTeamMatch);

        var lambdaHome = Math.Max(0.15, league.HomeGoals * homeAttack * awayDefence);
        var lambdaAway = Math.Max(0.15, league.AwayGoals * awayAttack * homeDefence);

        double pHome = 0, pDraw = 0, pAway = 0, best = -1;
        var bestScore = "1-1";
        for (var h = 0; h <= MaxGoals; h++)
        {
            for (var a = 0; a <= MaxGoals; a++)
            {
                var p = Poisson(lambdaHome, h) * Poisson(lambdaAway, a);
                if (h > a) pHome += p; else if (h == a) pDraw += p; else pAway += p;
                if (p > best) { best = p; bestScore = $"{h}-{a}"; }
            }
        }
        var total = pHome + pDraw + pAway;

        return new PreviewOdds(
            Math.Round(pHome / total, 3), Math.Round(pDraw / total, 3), Math.Round(pAway / total, 3),
            Math.Round(lambdaHome, 2), Math.Round(lambdaAway, 2), bestScore,
            homeAttack, homeDefence, awayAttack, awayDefence);
    }

    // Por partido, con dos decimales: lo mismo que enseña la previa y con lo que calcula.
    public static double Rate(int total, int played) => played == 0 ? 0 : Math.Round((double)total / played, 2);

    private static double Strength(double perMatch, int played, double leagueAverage)
    {
        if (leagueAverage <= 0 || double.IsNaN(perMatch)) return 1;
        var shrunk = (perMatch * played + leagueAverage * TeamPriorMatches) / (played + TeamPriorMatches);
        return Math.Clamp(shrunk / leagueAverage, 0.3, 3);
    }

    private static double Poisson(double lambda, int k)
    {
        var result = Math.Exp(-lambda);
        for (var i = 1; i <= k; i++) result *= lambda / i;
        return result;
    }
}

internal sealed record LeagueAverages(double HomeGoals, double AwayGoals, double GoalsPerTeamMatch, double HomeWinRate)
{
    // Las primeras jornadas dicen poco de la liga: las medias parten de las de una liga normal (1,4 goles el local y
    // 1,1 el visitante, con el peso de PriorMatches partidos) y se van ajustando a lo jugado.
    private const double PriorHomeGoals = 1.4;
    private const double PriorAwayGoals = 1.1;
    private const double PriorMatches = 10;

    public static LeagueAverages From(IReadOnlyCollection<Match> played) =>
        Of(played.Count, played.Sum(m => m.Score!.Home), played.Sum(m => m.Score!.Away), played.Count(m => m.Score!.Home > m.Score.Away));

    public static LeagueAverages Of(int matches, int homeGoals, int awayGoals, int homeWins)
    {
        var home = (homeGoals + PriorHomeGoals * PriorMatches) / (matches + PriorMatches);
        var away = (awayGoals + PriorAwayGoals * PriorMatches) / (matches + PriorMatches);
        var homeWinRate = matches == 0 ? 0 : (double)homeWins / matches;
        return new LeagueAverages(home, away, (home + away) / 2, homeWinRate);
    }
}
