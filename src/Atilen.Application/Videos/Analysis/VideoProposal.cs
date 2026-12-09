using Atilen.Domain.OfficialSheets;

namespace Atilen.Application.Videos.Analysis;

// acta-propuesta.json del analizador, leído sin fiarse de él: lo que falte vale cero y lo que no cuadre se recorta.
// Trae los datos de equipo desde los dos lados y una línea por jugador. Desde la versión 2, con el acta oficial, cada
// línea es un jugador identificado por el dorsal que se le lee en el vídeo (como mucho los que jugaron) y cada equipo dice
// de qué lado del acta es; antes (o sin acta), cada línea es un jugador seguido («tracklet») y el cuerpo técnico dice
// cuál es su equipo y asigna cada línea a una ficha.
public sealed record VideoProposal(IReadOnlyList<VideoProposalTeam> Teams, IReadOnlyList<VideoProposalPlayer> Players, bool Identified = false)
{
    public static VideoProposal Parse(string json) => VideoProposalFile.Parse(json);

    // Segundos con jugadores a la vista sin identificar, por equipo (0, 1).
    public IReadOnlyDictionary<int, int> UnidentifiedSeconds { get; init; } = new Dictionary<int, int>();

    // Desde Ojeador 2.3.0; null en análisis anteriores.
    public VideoBallInPlay? BallInPlay { get; init; }

    public VideoProposalTeam? Team(int index) => Teams.FirstOrDefault(t => t.Index == index);

    // Con el acta oficial, el analizador dice de qué lado es cada equipo por los dorsales y cruza los nombres con ese
    // lado: el equipo de la plantilla es el de su lado y no se elige. Sin acta (o sin lado) no se sabe.
    public int? TeamOn(MatchSide side) => Identified ? Teams.FirstOrDefault(t => t.Side == side)?.Index : null;
}

// Cuánto se puede fiar uno de la posesión: el analizador solo la mide sobre el tiempo con balón visto o interpolado y
// la da por baja cuando ese tiempo es poco. Con baja se enseña, pero no se vuelca al acta.
public enum VideoPossessionConfidence
{
    Low = 1,
    Medium = 2,
    High = 3,
}

// El balón medido sobre el tiempo de juego: mientras está parado (fueras, faltas, saques, cambios) no verlo no es un fallo.
// InPlayPct es la parte del tramo con el balón en juego; SeenPct y TrackedPct, la del tiempo en juego con el balón visto y
// con su trayectoria (visto o en un hueco corto seguido con la cámara).
public sealed record VideoBallInPlay(decimal InPlayPct, decimal SeenPct, decimal TrackedPct);

// Los datos de un equipo, «a favor»: lo que es en contra para un equipo es lo que tiene a favor el otro (las faltas que
// recibe uno son las que comete el otro, y los fueras de juego del rival son los que le pitan a él).
public sealed record VideoProposalTeam(
    int Index,
    MatchSide? Side,
    string? Color,
    int? PossessionPct,
    VideoPossessionConfidence? PossessionConfidence,
    decimal? PossessionBallPct,
    int Shots,
    int ShotsOnTarget,
    int Corners,
    int ThrowIns,
    int GoalKicks,
    int Goals,
    int Fouls = 0,
    int Offsides = 0)
{
    // La posesión que se puede llevar al acta: la hay y no es de confianza baja.
    public int? UsablePossessionPct => PossessionConfidence == VideoPossessionConfidence.Low ? null : PossessionPct;

    // Desde Ojeador 2.1.2; null en análisis anteriores.
    public VideoTeamMoments? Moments { get; init; }
}

public sealed record VideoProposalPlayer(
    int Tracklet,
    int Team,
    bool Goalkeeper,
    string? CropFile,
    int MinutesVisible,
    string From,
    string To,
    int DistanceM,
    int? ShirtNumber,
    VideoPlayerActions Actions)
{
    // El dorsal se leyó en el vídeo (y, con el acta oficial, es el de alguien que jugó en esos minutos).
    public bool ShirtFromVideo { get; init; }

    // Nombre del jugador con ese dorsal en el acta oficial.
    public string? SheetName { get; init; }

    // Parte de las lecturas de sus tramos que dicen ese dorsal (0-1).
    public decimal? ShirtConfidence { get; init; }

    // Tramos seguidos que se han juntado en este jugador.
    public int Pieces { get; init; } = 1;

    // Desde Ojeador 2.1.2; null en análisis anteriores.
    public VideoPlayerMoments? Moments { get; init; }
}

// El segundo del archivo de vídeo (a la décima, el mismo archivo que se reproduce) de cada cosa que cuenta la propuesta
// de un jugador, para verla en el vídeo. Son las mismas que sus acciones, salvo los goles que salen del acta oficial
// cerrada sin que el vídeo los viera; de los pases, los completados y los fallados por separado.
public sealed record VideoPlayerMoments(
    IReadOnlyList<decimal> Shots,
    IReadOnlyList<decimal> ShotsOnTarget,
    IReadOnlyList<decimal> Goals,
    IReadOnlyList<decimal> Saves,
    IReadOnlyList<decimal> Recoveries,
    IReadOnlyList<decimal> BallLosses,
    IReadOnlyList<decimal> PassesCompleted,
    IReadOnlyList<decimal> PassesFailed,
    IReadOnlyList<decimal> Fouls,
    IReadOnlyList<decimal> FoulsReceived,
    IReadOnlyList<decimal> Offsides)
{
    // Los saques del portero, desde Ojeador 2.2.0; vacío en análisis anteriores.
    public IReadOnlyList<decimal> Distributions { get; init; } = [];
}

// Lo mismo para los datos de un equipo, «a favor»: los momentos en contra son los del otro equipo.
public sealed record VideoTeamMoments(
    IReadOnlyList<decimal> Shots,
    IReadOnlyList<decimal> ShotsOnTarget,
    IReadOnlyList<decimal> Goals,
    IReadOnlyList<decimal> Corners,
    IReadOnlyList<decimal> ThrowIns,
    IReadOnlyList<decimal> GoalKicks,
    IReadOnlyList<decimal> Fouls,
    IReadOnlyList<decimal> Offsides);

public sealed record VideoPlayerActions(
    int Shots,
    int ShotsOnTarget,
    int Goals,
    int Saves,
    int Recoveries,
    int BallLosses,
    int PassesCompleted,
    int PassesAttempted,
    int Touches,
    int Fouls = 0,
    int FoulsReceived = 0,
    int Offsides = 0,
    int Distributions = 0)
{
    public static readonly VideoPlayerActions None = new(0, 0, 0, 0, 0, 0, 0, 0, 0);

    // Lo que se puede llevar al acta (los toques, las faltas recibidas, los fueras de juego y los saques del portero,
    // los balones que pone en juego desde su área, no tienen casilla).
    public bool HasSheetData => Shots > 0 || Goals > 0 || Saves > 0 || Recoveries > 0 || BallLosses > 0 || PassesAttempted > 0 || Fouls > 0;

    public VideoPlayerActions Plus(VideoPlayerActions other) => new(
        Shots + other.Shots, ShotsOnTarget + other.ShotsOnTarget, Goals + other.Goals, Saves + other.Saves,
        Recoveries + other.Recoveries, BallLosses + other.BallLosses, PassesCompleted + other.PassesCompleted,
        PassesAttempted + other.PassesAttempted, Touches + other.Touches, Fouls + other.Fouls,
        FoulsReceived + other.FoulsReceived, Offsides + other.Offsides, Distributions + other.Distributions);
}
