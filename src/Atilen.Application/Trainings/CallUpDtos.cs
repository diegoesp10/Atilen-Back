using System.ComponentModel;
using Atilen.Application.Matches;
using Atilen.Application.Squads.Injuries;
using Atilen.Application.Squads.Suspensions;
using Atilen.Domain.Squads;
using Atilen.Domain.Trainings;

namespace Atilen.Application.Trainings;

public sealed record CallUpEntryDto(
    Guid Id,
    Guid SquadPlayerId,
    string PlayerName,
    int? ShirtNumber,
    bool Linked,
    bool Called,
    [property: Description("Pending (sin firmar), Confirmed (el convocado la ha firmado) o Acknowledged (el no convocado se ha dado por enterado).")]
    CallUpResponse Response,
    DateTimeOffset? RespondedAt,
    [property: Description("Cuándo le llegó el aviso de la convocatoria (un check); null si no se ha enviado o no tiene cuenta.")]
    DateTimeOffset? SentAt,
    [property: Description("Cuándo la abrió por primera vez (doble check); null si aún no la ha visto. Firmarla también cuenta como vista.")]
    DateTimeOffset? SeenAt,
    [property: Description("Está lesionado el día del partido: no puede ir convocado.")]
    bool Injured = false,
    [property: Description("La lesión; solo para el club, el cuerpo técnico y el propio jugador.")]
    InjuryBriefDto? Injury = null,
    [property: Description("Está sancionado para este partido (5.ª amarilla o expulsión en un partido anterior): no puede ir convocado.")]
    bool Suspended = false,
    SuspensionBriefDto? Suspension = null,
    [property: Description("Amarillas del ciclo que lleva al empezar el partido (de 0 a 4): con 4, la siguiente le cuesta un partido.")]
    int CycleYellows = 0,
    [property: Description("Causó baja en la plantilla después del partido: la línea es historial.")]
    bool Left = false)
{
    [Description("Apercibido para este partido: cuatro amarillas del ciclo y ninguna sanción; con una más se pierde el siguiente de liga. Misma regla que en la plantilla.")]
    public bool Warned => !Suspended && CycleYellows >= SuspensionCalendar.YellowsPerSuspension - 1;
}

public sealed record CallUpCountsDto(
    int Called,
    int Confirmed,
    int Pending,
    int Acknowledged,
    [property: Description("Jugadores con cuenta a los que les ha llegado la convocatoria.")]
    int Sent,
    [property: Description("Jugadores que la han abierto.")]
    int Seen);

public sealed record CallUpSummaryDto(
    Guid CallUpId,
    Guid MatchId,
    CallUpStatus Status,
    DateTimeOffset? PublishedAt,
    CallUpCountsDto Counts,
    [property: Description("La línea de quien mira, si es un jugador de la plantilla y la convocatoria está publicada.")]
    CallUpEntryDto? Mine);

public sealed record CallUpStampDto(
    [property: Description("La misma huella que trae la convocatoria (stamp) mientras no cambie nada de lo que se ve.")]
    string Stamp);

public sealed record MatchCallUpDto(
    [property: Description("null si el cuerpo técnico aún no ha empezado la convocatoria de este partido.")]
    Guid? Id,
    Guid SquadId,
    MatchDto Match,
    CallUpStatus Status,
    DateTimeOffset? MeetAt,
    [property: Description("Campo de la liga donde se cita; null si no se ha elegido o se ha escrito otro sitio (meetPlace).")]
    Atilen.Application.Grounds.GroundDto? MeetGround,
    [property: Description("Sitio escrito a mano cuando no es un campo de la liga (obras, campo alternativo…).")]
    string? MeetPlace,
    string? Notes,
    DateTimeOffset? PublishedAt,
    [property: Description("El partido ya ha empezado: la convocatoria se ve pero ya no se cambia ni se contesta.")]
    bool Closed,
    IReadOnlyList<CallUpEntryDto> Entries,
    CallUpCountsDto Counts,
    bool CanEdit,
    [property: Description("La línea de quien mira, si es un jugador de la plantilla.")]
    CallUpEntryDto? Mine,
    [property: Description("El campo del partido: el que trae el partido o, si no trae, el habitual del equipo local. Es el que se propone para la cita.")]
    Atilen.Application.Grounds.GroundDto? MatchGround = null,
    [property: Description("A cuántos se convoca: el número fijo de la plantilla o el de esta convocatoria. null: aún no se ha dicho (o es de antes de que existiera).")]
    int? Size = null,
    [property: Description("La plantilla tiene un número fijo: manda ese y no se pregunta.")]
    bool SizeFixed = false,
    [property: Description("Sin número todavía: el de la última convocatoria, para proponerlo al preguntar. Solo para quien la prepara.")]
    int? SuggestedSize = null,
    [property: Description("Huella de lo que se ve (quién va, firmas, vistos, cita y si el partido ha empezado). GET …/callup/stamp da la de ahora: si no coincide, algo ha cambiado y hay que volver a pedir la convocatoria.")]
    string Stamp = "",
    [property: Description("Es el próximo partido del equipo que aún no ha empezado: el de la convocatoria que toca preparar.")]
    bool IsNext = false,
    [property: Description("Quien mira ve lo del cuerpo técnico (borrador, vistos y firmas de cada uno): el cuerpo técnico o, solo para consultar, el club. Preparar y enviar es CanEdit, solo del cuerpo técnico.")]
    bool CanSupervise = false);

public sealed record MyCallUpDto(
    Guid CallUpId,
    Guid SquadId,
    string TeamName,
    MatchDto Match,
    DateTimeOffset? MeetAt,
    Atilen.Application.Grounds.GroundDto? MeetGround,
    string? MeetPlace,
    string? Notes,
    DateTimeOffset PublishedAt,
    bool Closed,
    CallUpEntryDto Mine);
