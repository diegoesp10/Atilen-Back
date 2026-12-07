namespace Atilen.Domain.Matches;

public interface IMatchPreviewCheckStore
{
    // Todas, con seguimiento: el trabajo de los aciertos las pone al día.
    Task<IReadOnlyList<MatchPreviewCheck>> GetAllAsync(CancellationToken cancellationToken = default);

    // Las de unas temporadas, solo para leer.
    Task<IReadOnlyList<MatchPreviewCheck>> GetBySeasonsAsync(IEnumerable<Guid> seasonIds, CancellationToken cancellationToken = default);

    void Add(MatchPreviewCheck check);

    void Remove(MatchPreviewCheck check);
}
