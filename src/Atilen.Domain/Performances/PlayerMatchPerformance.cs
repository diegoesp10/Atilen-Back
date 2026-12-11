using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Matches;
using Atilen.Domain.Players;
using Atilen.Domain.Squads;

namespace Atilen.Domain.Performances;

public sealed class PlayerMatchPerformance : AggregateRoot
{
    public Guid SquadId { get; private set; }
    public Guid SquadPlayerId { get; private set; }
    public Guid MatchId { get; private set; }
    public Guid TeamId { get; private set; }
    public Guid SeasonId { get; private set; }

    public bool Started { get; private set; }
    public int MinutesPlayed { get; private set; }
    public int Goals { get; private set; }
    public int Assists { get; private set; }
    public int Shots { get; private set; }
    public int ShotsOnTarget { get; private set; }
    public int KeyPasses { get; private set; }
    public int Tackles { get; private set; }
    public int Interceptions { get; private set; }
    public int Saves { get; private set; }
    public int YellowCards { get; private set; }
    public bool RedCard { get; private set; }
    public int Fouls { get; private set; }
    public int BallLosses { get; private set; }
    public int Recoveries { get; private set; }
    public int PassesCompleted { get; private set; }
    public int PassesAttempted { get; private set; }
    public int Clearances { get; private set; }

    public double? Rating { get; private set; }

    // Del acta oficial cerrada: los goles que encajó el equipo mientras él estaba en el campo. Null si no se sabe (sin
    // acta, o le faltan goles): entonces cuenta la parte de los del partido que le toca por sus minutos.
    public int? GoalsConcededOnPitch { get; private set; }

    // Las acciones (tiros, pases, paradas, recuperaciones, pérdidas) las puso el vídeo, que solo las cuenta mientras
    // identifica al jugador: hasta que el cuerpo técnico guarda el acta no entran en la nota, que si no puntuaría cuánto
    // se le ve.
    public bool ActionsFromVideo { get; private set; }

    public string? Notes { get; private set; }

    public Guid? RecordedByCoachId { get; private set; }
    public Guid? RecordedByClubId { get; private set; }
    public DateTimeOffset LoggedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    // Sube cada vez que alguien guarda la línea (no con los recálculos de la nota): con ella, quien guarda sobre lo que
    // leyó antes no pisa sin enterarse lo que otro guardó mientras tanto (SheetVersion).
    public int Revision { get; private set; }

    public int? ShirtNumber { get; private set; }

    public int GoalContributions => Goals + Assists;

    // El dorsal del partido es el del acta oficial y no se escribe a mano: sin acta, o si el jugador no sale en ella, no
    // hay dorsal. Uno fuera de 1-99 en el acta se toma como que no se sabe.
    public bool SetOfficialShirtNumber(int? shirtNumber)
    {
        var number = shirtNumber is >= 1 and <= 99 ? shirtNumber : null;
        if (ShirtNumber == number) return false;
        ShirtNumber = number;
        return true;
    }

    private PlayerMatchPerformance() { }

    public static PlayerMatchPerformance Record(
        Squad squad, SquadPlayer player, Match match, SquadEditor editor, PerformanceStats stats, DateTimeOffset now)
    {
        PerformancePolicy.EnsureCanRecord(squad, editor, match, now);

        if (player.SquadId != squad.Id)
            throw new DomainException(ErrorCode.SquadPlayerNotMember);

        stats.EnsureValid();

        var performance = new PlayerMatchPerformance
        {
            Id = NewId(),
            SquadId = squad.Id,
            SquadPlayerId = player.Id,
            MatchId = match.Id,
            TeamId = squad.TeamId,
            SeasonId = match.SeasonId,
            RecordedByCoachId = editor.CoachId,
            RecordedByClubId = editor.ClubId,
            LoggedAt = now,
            UpdatedAt = now,
            Revision = 1,
        };
        performance.Apply(stats);
        performance.Recalculate(player, match);
        return performance;
    }

    public void Update(PerformanceStats stats, SquadPlayer player, Match match, SquadEditor editor, DateTimeOffset now)
    {
        stats.EnsureValid();
        Apply(stats);
        Recalculate(player, match);
        RecordedByCoachId = editor.CoachId;
        RecordedByClubId = editor.ClubId;
        UpdatedAt = now;
        Revision++;
    }

    // Se junta con la otra ficha de la misma persona: la línea pasa a ella y la nota se recalcula con su posición.
    public void MoveToSquadPlayer(SquadPlayer player, Match match)
    {
        if (player.SquadId != SquadId || match.Id != MatchId)
            throw new DomainException(ErrorCode.SheetLineMismatch);

        SquadPlayerId = player.Id;
        Revision++;
        Recalculate(player, match);
    }

    public RatingBreakdown? Recalculate(SquadPlayer player, Match match)
    {
        if (player.Id != SquadPlayerId || match.Id != MatchId)
            throw new DomainException(ErrorCode.SheetLineMismatch);

        var breakdown = Breakdown(player.Position, match);
        Rating = breakdown?.Total;
        return breakdown;
    }

    public void MarkActionsFromVideo(bool fromVideo, SquadPlayer player, Match match)
    {
        if (ActionsFromVideo == fromVideo) return;
        ActionsFromVideo = fromVideo;
        Recalculate(player, match);
    }

    // Devuelve si cambió (y con él, la nota).
    public bool SetGoalsConcededOnPitch(int? goals, SquadPlayer player, Match match)
    {
        if (goals is < 0) throw new ArgumentOutOfRangeException(nameof(goals));
        if (GoalsConcededOnPitch == goals) return false;
        GoalsConcededOnPitch = goals;
        Recalculate(player, match);
        return true;
    }

    // Sin resultado no hay nota: la parte del resultado y la de los goles encajados no se saben. El acta interna se escribe
    // desde la hora del partido y la nota sale tras la copia de los datos reales que trae el resultado.
    public RatingBreakdown? Breakdown(Position? position, Match match) =>
        match.GoalsFor(TeamId) is { } goalsFor && match.GoalsAgainst(TeamId) is { } goalsAgainst
            ? PerformanceRating.Calculate(RatedStats(), position, goalsFor, goalsAgainst, GoalsConcededOnPitch)
            : null;

    private PerformanceStats RatedStats() => ActionsFromVideo
        ? ToStats() with { Shots = 0, ShotsOnTarget = 0, Saves = 0, BallLosses = 0, Recoveries = 0, PassesCompleted = 0, PassesAttempted = 0 }
        : ToStats();

    // Lo que llega ya es lo que hay guardado: guardar otra vez no cambia nada (un reenvío tras un corte de la conexión).
    public bool AlreadyHas(PerformanceStats stats) => ToStats() == stats with { Notes = NormalizedNotes(stats.Notes) };

    private static string? NormalizedNotes(string? notes) => string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();

    public PerformanceStats ToStats() => new(
        Started, MinutesPlayed, Goals, Assists, Shots, ShotsOnTarget, KeyPasses,
        Tackles, Interceptions, Saves, YellowCards, RedCard, Notes, Fouls,
        BallLosses, Recoveries, PassesCompleted, PassesAttempted, Clearances);

    private void Apply(PerformanceStats stats)
    {
        Started = stats.Started;
        MinutesPlayed = stats.MinutesPlayed;
        Goals = stats.Goals;
        Assists = stats.Assists;
        Shots = stats.Shots;
        ShotsOnTarget = stats.ShotsOnTarget;
        KeyPasses = stats.KeyPasses;
        Tackles = stats.Tackles;
        Interceptions = stats.Interceptions;
        Saves = stats.Saves;
        YellowCards = stats.YellowCards;
        RedCard = stats.RedCard;
        Fouls = stats.Fouls;
        BallLosses = stats.BallLosses;
        Recoveries = stats.Recoveries;
        PassesCompleted = stats.PassesCompleted;
        PassesAttempted = stats.PassesAttempted;
        Clearances = stats.Clearances;
        Notes = NormalizedNotes(stats.Notes);
    }
}
