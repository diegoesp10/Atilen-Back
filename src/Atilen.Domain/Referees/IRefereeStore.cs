namespace Atilen.Domain.Referees;

public interface IRefereeStore
{
    Task<Referee?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Referee>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default);
    Task<Referee?> GetByNormalizedNameAsync(string normalizedName, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Referee>> GetAllAsync(CancellationToken cancellationToken = default);
    void Add(Referee referee);

    Task<IReadOnlyList<MatchOfficial>> GetOfficialsAsync(Guid matchId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MatchOfficial>> GetOfficialsByMatchesAsync(IEnumerable<Guid> matchIds, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MatchOfficial>> GetOfficialsByRefereeAsync(Guid refereeId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MatchOfficial>> GetAllOfficialsAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<OfficialAppearanceRow>> GetAllAppearancesAsync(CancellationToken cancellationToken = default);
    void AddOfficial(MatchOfficial official);

    Task<IReadOnlyList<RefereeDesignation>> GetDesignationsAsync(Guid matchId, CancellationToken cancellationToken = default);
    void AddDesignation(RefereeDesignation designation);
    void RemoveDesignation(RefereeDesignation designation);

    // Partidos de esos equipos con equipo arbitral desde esa fecha (para pedir sus notas).
    Task<IReadOnlyList<Guid>> GetMatchesWithOfficialsAsync(IEnumerable<Guid> teamIds, DateTimeOffset since, CancellationToken cancellationToken = default);

    // Actas guardadas de esa web cuyo partido aún no tiene equipo arbitral.
    Task<IReadOnlyList<OfficialsSource>> GetSheetsWithoutOfficialsAsync(string sheetProvider, CancellationToken cancellationToken = default);

    // Partidos jugados del proveedor de datos sin equipo arbitral que toca buscar en su web (nunca buscados, o buscados
    // hace más de retryAfter y menos de maxAttempts veces), los más recientes primero.
    Task<IReadOnlyList<OfficialsSource>> GetMatchesToLookUpAsync(
        string provider, DateTimeOffset now, TimeSpan retryAfter, int maxAttempts, int max, CancellationToken cancellationToken = default);
    Task<MatchOfficialLookup?> GetLookupAsync(Guid matchId, CancellationToken cancellationToken = default);
    void AddLookup(MatchOfficialLookup lookup);

    Task<IReadOnlyList<RefereeRating>> GetRatingsByMatchesAsync(IEnumerable<Guid> matchIds, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<RefereeRating>> GetRatingsByRefereeAsync(Guid refereeId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<RatingScoreRow>> GetAllScoresAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<RoleScoreTotal>> GetScoreTotalsAsync(IEnumerable<Guid> refereeIds, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<RefereeRating>> GetAllRatingsAsync(CancellationToken cancellationToken = default);
    Task<RefereeRating?> GetRatingByIdAsync(Guid id, CancellationToken cancellationToken = default);
    // La nota a la que va adjunta una jugada (por el Id de la jugada adjunta, no el de su recorte).
    Task<RefereeRating?> GetRatingByClipAsync(Guid ratingClipId, CancellationToken cancellationToken = default);
    // Las notas con comentario, de la más reciente a la más antigua (para la moderación).
    Task<IReadOnlyList<RefereeRating>> GetCommentedRatingsAsync(int max, CancellationToken cancellationToken = default);
    // Las notas con jugadas adjuntas, de la más reciente a la más antigua (para la moderación).
    Task<IReadOnlyList<RefereeRating>> GetRatingsWithClipsAsync(int max, CancellationToken cancellationToken = default);
    void AddRating(RefereeRating rating);
}
