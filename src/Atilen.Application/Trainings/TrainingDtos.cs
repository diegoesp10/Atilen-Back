using System.ComponentModel;
using Atilen.Application.Squads.Injuries;
using Atilen.Domain.Trainings;

namespace Atilen.Application.Trainings;

public sealed record TrainingKindDto(TrainingKind Kind, string Label, string Description);

public sealed record ExerciseTypeDto(ExerciseType Type, string Label, string Description);

public sealed record TrainingCatalogDto(
    IReadOnlyList<TrainingKindDto> Kinds,
    IReadOnlyList<ExerciseTypeDto> ExerciseTypes,
    int MinDurationMinutes,
    int MaxDurationMinutes,
    int MaxItems,
    [property: Description("Sesiones como mucho al crear un entrenamiento con repetición semanal.")]
    int MaxSeriesSessions);

public sealed record ExerciseDto(
    Guid Id,
    string Name,
    ExerciseType Type,
    string TypeLabel,
    int DurationMinutes,
    string? Description,
    string? Material,
    DateTimeOffset UpdatedAt);

public sealed record TrainingItemDto(
    Guid Id,
    int Order,
    [property: Description("Ejercicio de la biblioteca del que se copió; null si se escribió suelto o se borró de la biblioteca.")]
    Guid? ExerciseId,
    string Name,
    ExerciseType Type,
    string TypeLabel,
    int DurationMinutes,
    string? Notes,
    [property: Description("Quién lo hace: posiciones; vacío = toda la plantilla.")]
    IReadOnlyList<Atilen.Domain.Players.Position> Positions);

// La foto del jugador la pone el frontal con la ficha de la plantilla, que ya tiene cargada.
public sealed record TrainingAttendanceDto(
    [property: Description("Ficha de la plantilla; null si la línea es de un jugador de prueba.")]
    Guid? SquadPlayerId,
    [property: Description("Jugador de prueba (sin ficha); null si la línea es de un jugador de la plantilla.")]
    Guid? TrialPlayerId,
    string PlayerName,
    int? ShirtNumber,
    [property: Description("Tiene cuenta vinculada: puede avisar de que falta desde la app.")]
    bool Linked,
    [property: Description("Viene a prueba, sin ficha en la plantilla.")]
    bool Trial,
    [property: Description("Acabada la sesión, lo que fue: Attended (vino) o Missed (faltó); antes, Expected o WillMiss si aún no se ha pasado lista.")]
    AttendanceStatus Status,
    string? Reason,
    DateTimeOffset UpdatedAt,
    [property: Description("Faltó habiendo avisado antes (solo en sesiones acabadas).")]
    bool Warned = false,
    [property: Description("Estaba lesionado el día de la sesión: no entrena y no se le pasa lista (no cuenta como falta).")]
    bool Injured = false,
    [property: Description("La lesión que se lo impide; solo para el club, el cuerpo técnico y el propio jugador (los compañeros ven solo Injured).")]
    InjuryBriefDto? Injury = null,
    [property: Description("Causó baja en la plantilla después de esta sesión: su línea es historial.")]
    bool Left = false,
    [property: Description("Se lesionó en esta sesión: estuvo (se le pasa lista como a los demás) y desde aquí está de baja. Solo para quien ve sus lesiones.")]
    bool InjuredHere = false,
    [property: Description("La lesión que se hizo aquí, para verla o corregirla; solo para el club, el cuerpo técnico y el propio jugador.")]
    InjuryBriefDto? HereInjury = null,
    [property: Description("Cuándo contestó el propio jugador desde la app (voy o no podré ir); null si no ha contestado. Con Expected (o Attended, acabada), ha confirmado que va.")]
    DateTimeOffset? RespondedAt = null);

public sealed record AttendanceCountsDto(
    int Expected,
    int WillMiss,
    int Attended,
    int Missed,
    [property: Description("Lesionados ese día: no cuentan en lo demás.")]
    int Injured = 0,
    [property: Description("Jugadores de la plantilla a los que les toca la sesión, lesionados incluidos (sin los de prueba).")]
    int Players = 0,
    [property: Description("De la plantilla y sin lesionar, los que han contestado ellos mismos desde la app (voy o no podré ir).")]
    int Answered = 0,
    [property: Description("De los que han contestado, los que han confirmado que van y siguen contando con venir (o vinieron, acabada la sesión).")]
    int Confirmed = 0,
    [property: Description("Jugadores de prueba apuntados que cuentan con venir (o vinieron, acabada la sesión).")]
    int Trials = 0);

public sealed record TrialPlayerDto(
    Guid Id,
    string FullName,
    string? Notes,
    DateTimeOffset CreatedAt,
    [property: Description("Entrenamientos en los que se le ha apuntado.")]
    int Sessions,
    [property: Description("Entrenamientos a los que vino.")]
    int Attended,
    [property: Description("Ficha de la plantilla que se le hizo; null mientras siga a prueba.")]
    Guid? PromotedSquadPlayerId,
    DateTimeOffset? PromotedAt);

public sealed record TrainingSessionDto(
    Guid Id,
    Guid SquadId,
    [property: Description("Las sesiones creadas juntas con repetición semanal comparten SeriesId.")]
    Guid? SeriesId,
    TrainingKind Kind,
    string KindLabel,
    string Title,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    int DurationMinutes,
    string? Location,
    string? Notes,
    [property: Description("Minutos que suman los ejercicios preparados.")]
    int PlannedMinutes,
    bool Started,
    [property: Description("Ya ha acabado: no se puede cambiar; solo se pasa lista de quién vino y quién faltó.")]
    bool Finished,
    IReadOnlyList<TrainingItemDto> Items,
    [property: Description("Para el cuerpo técnico y el club, un jugador de la plantilla por línea (y los de prueba apuntados a esta sesión), con lo que se sabe de él. Un jugador recibe solo su propia línea: lo de sus compañeros lo tiene resumido en Counts.")]
    IReadOnlyList<TrainingAttendanceDto> Attendance,
    AttendanceCountsDto Counts,
    [property: Description("Quien mira puede editar la sesión: solo el cuerpo técnico vigente.")]
    bool CanEdit,
    [property: Description("La línea de quien mira, si es un jugador de la plantilla.")]
    TrainingAttendanceDto? Mine,
    [property: Description("Quien mira ve lo del cuerpo técnico (motivos de las faltas...): el cuerpo técnico o, solo para consultar, el club.")]
    bool CanSupervise = false);

public sealed record TrainingSummaryDto(
    Guid Id,
    Guid SquadId,
    Guid? SeriesId,
    TrainingKind Kind,
    string KindLabel,
    string Title,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    int DurationMinutes,
    string? Location,
    int ItemsCount,
    int PlannedMinutes,
    bool Started,
    bool Finished,
    AttendanceCountsDto Counts,
    TrainingAttendanceDto? Mine);

public sealed record MyTrainingDto(
    TrainingSummaryDto Session,
    [property: Description("Equipo de la plantilla del jugador.")]
    string TeamName,
    Guid SquadId);
