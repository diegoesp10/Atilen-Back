using System.ComponentModel;
using Atilen.Application.Matches;

namespace Atilen.Application.Attendance;

// La taquilla en directo: el día del partido se abre, quien está en la puerta va tocando un botón por cada persona que entra
// (con su tipo de entrada o sin entrada) y al acabar se cierra, y el partido queda apuntado. Puede llevarla la cuenta del
// club o quien tenga el enlace de la puerta, desde uno o varios móviles a la vez: cada toque lleva su identificador, así que
// los reintentos y las colas sin cobertura no cuentan nada dos veces y dos puertas no se pisan.

public enum BoxOfficeStatus
{
    NotOpened,
    Open,
    Closed,
}

[Description("Un tipo de entrada en la taquilla en directo: cuántas lleva (a mano y en la puerta), lo que suman y cuántas ha apuntado este móvil.")]
public sealed record BoxOfficeTicketDto(Guid Id, string Name, int PriceCents, int Count, long AmountCents, int Mine);

public sealed record BoxOfficeDto(
    Guid MatchId,
    string TeamName,
    MatchDto Match,
    string Currency,
    [property: Description("NotOpened (sin abrir), Open (abierta) o Closed (cerrada).")]
    BoxOfficeStatus Status,
    [property: Description("Ahora se puede abrir: el día del partido. La cuenta del club también la vuelve a abrir si se cerró; con el enlace de la puerta, solo la primera vez.")]
    bool CanOpen,
    [property: Description("La mira quien tiene el enlace de la puerta (sin cuenta).")]
    bool ByDoor,
    DateTimeOffset? OpenedAt,
    DateTimeOffset? ClosedAt,
    IReadOnlyList<BoxOfficeTicketDto> Tickets,
    [property: Description("Personas sin entrada (socios, invitados...).")]
    int FreeEntries,
    int FreeEntriesMine,
    [property: Description("Personas que han entrado: con entrada y sin ella.")]
    int People,
    long RevenueCents,
    [property: Description("Lo apuntado desde este móvil (deviceId): para cuadrar la caja de cada puerta.")]
    int PeopleMine,
    long RevenueMineCents,
    [property: Description("Otros móviles que han apuntado entradas en el último cuarto de hora (las otras puertas).")]
    int OtherDevices,
    [property: Description("Huella: cambia con cualquier toque, «Deshacer» o cambio de la taquilla.")]
    string Stamp,
    [property: Description("Código del enlace de la puerta; solo para la cuenta del club.")]
    string? DoorToken,
    [property: Description("Último día en que vale el enlace de la puerta (el siguiente al del partido).")]
    DateOnly? DoorLinkLastDay,
    [property: Description("Si es un partido propio del club (amistoso, copa, torneo u otro): su tipo, rival y nombre; null en los de liga.")]
    OwnMatchDto? Own = null);

public sealed record BoxOfficeStampDto(string Stamp);

[Description("Un toque que no se ha guardado y por qué (código del catálogo de errores).")]
public sealed record RejectedOperationDto(Guid Id, string Code);

public sealed record BoxOfficeEntriesResultDto(BoxOfficeDto BoxOffice, IReadOnlyList<RejectedOperationDto> Rejected);
