using System.ComponentModel;
using Atilen.Application.Matches;

namespace Atilen.Application.Attendance;

[Description("Un tipo de entrada de la taquilla con su precio en céntimos, las vendidas (a mano y en la puerta) y lo que suman.")]
public sealed record TicketSaleDto(Guid Id, string Name, int PriceCents, int Sold, long AmountCents);

[Description("Un tipo de entrada y su precio, para proponerlo en la siguiente taquilla.")]
public sealed record TicketTypeDto(string Name, int PriceCents);

public sealed record MatchAttendanceDto(
    Guid MatchId,
    Guid TeamId,
    string TeamName,
    MatchDto Match,
    [property: Description("El partido ya ha empezado.")]
    bool Started,
    [property: Description("Hoy es el día del partido (hora de España).")]
    bool IsToday,
    [property: Description("Ahora se puede abrir (o volver a abrir) la taquilla en directo: el día del partido, sin estar ya abierta y sin estar aplazado ni cancelado.")]
    bool CanOpen,
    [property: Description("Ahora se puede apuntar o corregir a mano: desde el día del partido y con la taquilla cerrada.")]
    bool CanRecord,
    [property: Description("Ya tiene taquilla: se abrió en directo o se apuntó a mano.")]
    bool Recorded,
    [property: Description("Preparada (tipos, precios o el enlace de la puerta) pero todavía sin abrir ni apuntar.")]
    bool Prepared,
    [property: Description("La taquilla en directo está abierta.")]
    bool IsOpen,
    DateTimeOffset? OpenedAt,
    DateTimeOffset? ClosedAt,
    [property: Description("Personas que entraron (con entrada y sin ella); null si no se ha apuntado.")]
    int? Spectators,
    [property: Description("Personas que entraron sin entrada (socios, invitados...).")]
    int FreeEntries,
    int TicketsSold,
    long RevenueCents,
    IReadOnlyList<TicketSaleDto> Tickets,
    string? Notes,
    DateTimeOffset? UpdatedAt,
    [property: Description("Tiene un enlace para la puerta.")]
    bool HasDoorLink,
    [property: Description("Huella de lo apuntado: se manda al corregir para no pisar lo que haya entrado entretanto.")]
    string Stamp,
    [property: Description("Si es un partido propio del club (amistoso, copa, torneo u otro), sus datos para cambiarlo; null en los de liga.")]
    OwnMatchDto? Own = null);

[Description("Un equipo del club con taquilla: los que cubre su licencia, con la liga que juega en la temporada que se está viendo.")]
public sealed record ClubAttendanceTeamDto(
    Guid TeamId,
    string TeamName,
    string ShortName,
    string? CrestUrl,
    [property: Description("La liga del equipo en la temporada que se está viendo; null si todavía no tiene (sus partidos propios se llevan igual).")]
    string? CompetitionName);

public sealed record ClubAttendanceDto(
    [property: Description("La temporada de la app que se está viendo.")]
    string? SeasonLabel,
    string Currency,
    [property: Description("Todos los equipos del club que lleva la taquilla, en el orden del club (el primer equipo primero), también con teamId.")]
    IReadOnlyList<ClubAttendanceTeamDto> Teams,
    [property: Description("Los partidos en casa de los equipos del club en la temporada (los de liga y los propios), del más reciente al más antiguo, sin los cancelados (salvo que tengan taquilla).")]
    IReadOnlyList<MatchAttendanceDto> Matches,
    [property: Description("Los tipos de entrada y precios de la última taquilla, para proponerlos en la siguiente.")]
    IReadOnlyList<TicketTypeDto> LastTickets);
