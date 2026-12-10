namespace Atilen.Api.Tests.Isolation;

// Las cuentas que hacen las peticiones: las del club A (el que intenta llegar a lo ajeno), las del club B (el dueño de lo
// que se prueba) y quien no ha iniciado sesión. El club C solo es el rival de B en el partido de los cambios de horario,
// y el técnico libre, sin club, el que paga su licencia individual.
public enum Actor
{
    Anonymous,
    ClubA,
    CoachA,
    PlayerA,
    ClubB,
    CoachB,
    PlayerB,
    ClubC,
    CoachC,
    FreeCoach,
}

// Lo de cada club: su equipo y su plantilla de la temporada, el primer entrenador, un jugador con la cuenta vinculada a
// su ficha, otra ficha sin cuenta, un partido jugado y otro por jugar contra un rival sin club (así el otro club nunca es
// parte del partido), y una ficha de la plantilla federativa del equipo.
public sealed record Side(
    string Name,
    Guid ClubId,
    Guid TeamId,
    Guid RivalTeamId,
    Guid SquadId,
    Guid CoachId,
    Guid PlayerId,
    Guid LinkedSquadPlayerId,
    Guid SquadPlayerId,
    Guid PlayedMatchId,
    Guid UpcomingMatchId,
    Guid RosterEntryId,
    Guid InjuryProposalId,
    Guid SecondTeamId,
    Guid VideoId,
    Guid ProcessingVideoId,
    Guid RefereeId);

// El mundo de la prueba: lo sembrado y lo que van creando los dueños por la API (sus identificadores, por nombre).
public sealed class World(Side a, Side b, Guid seasonId, Guid competitionId, Guid derbyMatchId)
{
    private readonly Dictionary<string, string> _values = [];

    public Side A { get; } = a;

    public Side B { get; } = b;

    public Guid SeasonId { get; } = seasonId;

    public Guid CompetitionId { get; } = competitionId;

    // B contra C, por jugar: los dos clubes tienen licencia, así que pueden pedirse cambios de horario.
    public Guid DerbyMatchId { get; } = derbyMatchId;

    public Dictionary<Actor, string> Tokens { get; } = [];

    public string this[string key] =>
        _values.TryGetValue(key, out var value) ? value : throw new KeyNotFoundException($"Nadie ha creado «{key}» antes de usarlo.");

    public void Set(string key, string value) => _values[key] = value;

    public bool Has(string key) => _values.ContainsKey(key);
}
