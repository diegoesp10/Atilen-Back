using Atilen.Domain.Common;

namespace Atilen.Domain.Matches;

// Lo que daba la previa de un partido: el resultado más probable, con qué probabilidad (0-1) y el marcador más probable.
public sealed record PreviewForecast(PreviewPick Pick, double PickProbability, string MostLikelyScore);

// La previa de un partido ya jugado (la misma que se vio antes de empezar, solo con lo jugado antes) frente a cómo acabó.
// La guarda el trabajo «Aciertos de la previa» cada vez que llegan resultados, y los aciertos se cuentan de aquí por liga y
// jornada sin volver a calcular nada. Sin claves ajenas a propósito: la copia de los datos reales no borra un partido que
// use algo del entorno, y estas filas no deben retener ninguno (el trabajo quita las de los partidos que dejan de estar
// jugados).
public sealed class MatchPreviewCheck
{
    public const int MaxScoreLength = 7;

    public Guid MatchId { get; private set; }
    public Guid CompetitionId { get; private set; }
    public Guid SeasonId { get; private set; }
    public int Matchday { get; private set; }
    public DateTimeOffset KickoffAt { get; private set; }
    public Guid HomeTeamId { get; private set; }
    public Guid AwayTeamId { get; private set; }
    public int HomeGoals { get; private set; }
    public int AwayGoals { get; private set; }
    public PreviewPick Pick { get; private set; }
    public double PickProbability { get; private set; }
    public string MostLikelyScore { get; private set; } = "";

    // Acabó como daba por más probable (victoria local, empate o victoria visitante).
    public bool Hit { get; private set; }

    // Además, con el marcador más probable.
    public bool ExactScore { get; private set; }

    // Cuándo cambió por última vez (llegó el resultado, se corrigió o cambió la previa).
    public DateTimeOffset UpdatedAt { get; private set; }

    public PreviewPick Result => HomeGoals > AwayGoals ? PreviewPick.Home : HomeGoals == AwayGoals ? PreviewPick.Draw : PreviewPick.Away;

    private MatchPreviewCheck() { }

    public static MatchPreviewCheck For(Match match, Guid competitionId, PreviewForecast forecast, DateTimeOffset now)
    {
        var check = new MatchPreviewCheck { MatchId = match.Id };
        check.Refresh(match, competitionId, forecast, now);
        return check;
    }

    // Lo pone al día con el partido y la previa de ahora; devuelve si ha cambiado algo (solo entonces cambia UpdatedAt).
    public bool Refresh(Match match, Guid competitionId, PreviewForecast forecast, DateTimeOffset now)
    {
        if (match.Id != MatchId) throw new ArgumentException("La previa guardada es de otro partido.", nameof(match));
        var score = match.Score ?? throw new ArgumentException("Solo se guarda la previa de un partido jugado.", nameof(match));
        var mostLikely = Guard.NotEmpty(forecast.MostLikelyScore, nameof(forecast.MostLikelyScore), MaxScoreLength);

        if ((CompetitionId, SeasonId, Matchday, KickoffAt, HomeTeamId, AwayTeamId, HomeGoals, AwayGoals, Pick, PickProbability, MostLikelyScore)
            == (competitionId, match.SeasonId, match.Matchday, match.KickoffAt, match.HomeTeamId, match.AwayTeamId, score.Home, score.Away,
                forecast.Pick, forecast.PickProbability, mostLikely))
            return false;

        CompetitionId = Guard.NotEmpty(competitionId, nameof(competitionId));
        SeasonId = match.SeasonId;
        Matchday = match.Matchday;
        KickoffAt = match.KickoffAt;
        HomeTeamId = match.HomeTeamId;
        AwayTeamId = match.AwayTeamId;
        HomeGoals = score.Home;
        AwayGoals = score.Away;
        Pick = forecast.Pick;
        PickProbability = forecast.PickProbability;
        MostLikelyScore = mostLikely;
        Hit = Pick == Result;
        ExactScore = MostLikelyScore == score.ToString();
        UpdatedAt = now;
        return true;
    }
}
