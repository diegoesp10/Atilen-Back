namespace Atilen.Domain.Reschedules;

public interface IMatchRescheduleStore
{
    Task<MatchReschedule?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    // Todas las del partido, de la más reciente a la más antigua.
    Task<IReadOnlyList<MatchReschedule>> GetByMatchAsync(Guid matchId, CancellationToken cancellationToken = default);

    // Las de esos equipos que siguen abiertas o se cerraron después de closedAfter, de la más reciente a la más antigua.
    Task<IReadOnlyList<MatchReschedule>> GetForTeamsAsync(IReadOnlyCollection<Guid> teamIds, DateTimeOffset closedAfter, CancellationToken cancellationToken = default);

    // Las abiertas de cualquier partido (con seguimiento), para ponerlas al día con el calendario.
    Task<IReadOnlyList<MatchReschedule>> GetOpenAsync(CancellationToken cancellationToken = default);

    // Huella barata de lo de un partido: cuántas hay y cuándo cambió la última (para preguntar a menudo).
    Task<(int Count, int Entries, DateTimeOffset? LastUpdatedAt)> GetStampAsync(Guid matchId, CancellationToken cancellationToken = default);

    void Add(MatchReschedule reschedule);
}
