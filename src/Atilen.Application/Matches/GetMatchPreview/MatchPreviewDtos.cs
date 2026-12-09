using Atilen.Domain.Matches;

namespace Atilen.Application.Matches.GetMatchPreview;

public sealed record MatchPreviewDto(
    MatchDto Match,
    string CompetitionName,
    TeamPreviewDto Home,
    TeamPreviewDto Away,
    PredictionDto Prediction,
    IReadOnlyList<string> DataNotes,
    [property: System.ComponentModel.Description("Hasta cuándo cuentan los datos: el inicio del partido. Solo entra lo jugado antes (la previa de la jornada 1 no sabe nada de la 10).")]
    DateTimeOffset? AsOf = null,
    [property: System.ComponentModel.Description("Partidos de la liga jugados antes de este, en los que se basa la previa.")]
    int LeagueMatchesBefore = 0,
    [property: System.ComponentModel.Description("true si la clasificación se ha calculado con los resultados anteriores al partido (partido ya jugado o con jornadas posteriores ya disputadas); false si es la oficial de hoy.")]
    bool TableFromResults = false,
    [property: System.ComponentModel.Description("Enfrentamientos anteriores entre los dos equipos, de esta temporada y de las pasadas que estén guardadas.")]
    HeadToHeadDto? HeadToHead = null);

public sealed record HeadToHeadDto(
    int Played,
    [property: System.ComponentModel.Description("Victorias del local de este partido (jugara donde jugara aquellos).")]
    int HomeWins,
    int Draws,
    int AwayWins,
    int HomeGoals,
    int AwayGoals,
    [property: System.ComponentModel.Description("Temporadas distintas con algún enfrentamiento.")]
    int Seasons,
    [property: System.ComponentModel.Description("Del más reciente al más antiguo.")]
    IReadOnlyList<HeadToHeadMatchDto> Matches);

public sealed record HeadToHeadMatchDto(
    Guid MatchId,
    string SeasonLabel,
    string CompetitionName,
    int Matchday,
    DateTimeOffset KickoffAt,
    TeamRefDto HomeTeam,
    TeamRefDto AwayTeam,
    int HomeGoals,
    int AwayGoals,
    [property: System.ComponentModel.Description("Resultado para el local de este partido: W, D o L.")]
    string Outcome,
    [property: System.ComponentModel.Description("De la misma temporada y liga que este partido.")]
    bool SameSeason);

public sealed record TeamPreviewDto(
    TeamRefDto Team,
    int? Position,
    int Played,
    int Won,
    int Drawn,
    int Lost,
    int GoalsFor,
    int GoalsAgainst,
    int Points,
    double PointsPerMatch,
    double GoalsForPerMatch,
    double GoalsAgainstPerMatch,
    VenueRecordDto AtVenue,
    IReadOnlyList<FormResultDto> Form,
    int OfficialSheets,
    IReadOnlyList<PreviewPlayerDto> InFormPlayers,
    SetPiecesDto SetPieces);

public sealed record VenueRecordDto(string Label, int Played, int Won, int Drawn, int Lost, int GoalsFor, int GoalsAgainst);

public sealed record FormResultDto(
    Guid MatchId, int Matchday, string OpponentName, bool Home, int GoalsFor, int GoalsAgainst, string Outcome, Guid OpponentId, string? OpponentCrestUrl);

public sealed record PreviewPlayerDto(
    string Name,
    [property: System.ComponentModel.Description("El dorsal que más ha llevado en los partidos que ha jugado, según las actas oficiales.")]
    int? ShirtNumber,
    int Matches,
    int Started,
    int Minutes,
    int Goals,
    int PenaltyGoals,
    int YellowCards,
    int RedCards,
    int GoalsLastThree,
    double FormScore,
    [property: System.ComponentModel.Description("Foto de su ficha en la plantilla del equipo (mismo nombre), si la tiene.")]
    string? PhotoUrl);

public sealed record SetPiecesDto(int PenaltyGoalsFor, int PenaltyGoalsAgainst, int OwnGoalsFor, int OwnGoalsAgainst, int YellowCards, int RedCards);

public sealed record PredictionDto(
    double HomeWin,
    double Draw,
    double AwayWin,
    double ExpectedHomeGoals,
    double ExpectedAwayGoals,
    string MostLikelyScore,
    IReadOnlyList<string> Reasons,
    [property: System.ComponentModel.Description("El resultado que da la previa: el más probable (a igualdad, el local antes que el visitante y este antes que el empate). Con él se cuentan sus aciertos.")]
    PreviewPick Pick);
