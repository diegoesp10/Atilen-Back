namespace Atilen.Domain.Trainings;

public interface ITrainingStore
{
    Task<TrainingSession?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<TrainingSession>> GetBySquadAsync(Guid squadId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<TrainingSession>> GetUpcomingAsync(Guid squadId, DateTimeOffset from, int take, CancellationToken cancellationToken = default);

    // Las sesiones a las que vino (o se contaba con que viniera) un jugador de prueba.
    Task<IReadOnlyList<TrainingSession>> GetByTrialPlayerAsync(Guid trialPlayerId, CancellationToken cancellationToken = default);

    // Las sesiones con línea de ese jugador de la plantilla.
    Task<IReadOnlyList<TrainingSession>> GetBySquadPlayerAsync(Guid squadPlayerId, CancellationToken cancellationToken = default);

    // Por jugador de prueba de la plantilla: en cuántas sesiones está y a cuántas vino (en las ya acabadas, quien contaba
    // con venir cuenta como que vino).
    Task<IReadOnlyDictionary<Guid, TrialAttendanceCounts>> CountTrialAttendanceAsync(Guid squadId, DateTimeOffset now, CancellationToken cancellationToken = default);

    // Las sesiones de esas plantillas que empiezan en [from, to) y las líneas de sus jugadores de la plantilla (de todos o
    // solo de esos), sin cargar las sesiones enteras: para contar entrenamientos.
    Task<TrainingHistory> GetHistoryAsync(
        IReadOnlyCollection<Guid> squadIds, DateTimeOffset from, DateTimeOffset to, IReadOnlyCollection<Guid>? squadPlayerIds, CancellationToken cancellationToken = default);
    void Add(TrainingSession session);
    void Remove(TrainingSession session);
}
