namespace Atilen.Domain.Passes;

public interface IMatchPassRequestStore
{
    Task<MatchPassRequest?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MatchPassRequest>> GetByClubAsync(Guid clubId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MatchPassRequest>> GetByRequesterAsync(Guid userId, CancellationToken cancellationToken = default);
    void Add(MatchPassRequest request);
}
