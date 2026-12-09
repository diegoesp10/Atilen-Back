namespace Atilen.Domain.Passes;

public interface IMatchPassStore
{
    Task<MatchPass?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<MatchPass?> GetByCodeAsync(string code, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MatchPass>> GetBySquadMatchAsync(Guid squadId, Guid matchId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MatchPass>> GetRedeemedByAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MatchPass>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default);

    // Los que solo puede canjear esa cuenta: los de sus solicitudes aprobadas y los que le han mandado.
    Task<IReadOnlyList<MatchPass>> GetForUserAsync(Guid userId, CancellationToken cancellationToken = default);

    // Los que ha dado un técnico, desde el acta interna o desde «Mis pases».
    Task<IReadOnlyList<MatchPass>> GetCreatedByCoachAsync(Guid coachId, CancellationToken cancellationToken = default);

    // Todos los de un club: los que da el club, los de sus solicitudes aprobadas y los de su cuerpo técnico.
    Task<IReadOnlyList<MatchPass>> GetByClubAsync(Guid clubId, CancellationToken cancellationToken = default);

    // Los generados en el intervalo del filtro (por la fecha en que se generaron), para el histórico del administrador.
    Task<IReadOnlyList<MatchPass>> GetInRangeAsync(PassHistoryFilter filter, CancellationToken cancellationToken = default);

    void Add(MatchPass pass);
}
