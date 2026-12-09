namespace Atilen.Domain.Passes;

public interface IMatchPassPriceStore
{
    Task<MatchPassPrice?> GetAsync(Guid squadId, Guid matchId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MatchPassPrice>> GetByClubAsync(Guid clubId, CancellationToken cancellationToken = default);
    void Add(MatchPassPrice price);
    void Remove(MatchPassPrice price);
}
