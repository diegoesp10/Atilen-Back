namespace Atilen.Domain.Passes;

public interface IPassSaleStore
{
    Task<IReadOnlyList<PassSale>> GetByClubAsync(Guid clubId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PassSale>> GetAllAsync(CancellationToken cancellationToken = default);
    // Las ventas de los pases que cumplen el filtro del histórico (por la fecha en que se generó el pase).
    Task<IReadOnlyList<PassSale>> GetByPassFilterAsync(PassHistoryFilter filter, CancellationToken cancellationToken = default);
    void Add(PassSale sale);
}
