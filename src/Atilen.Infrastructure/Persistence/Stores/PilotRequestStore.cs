using Atilen.Domain.Pilot;
using Microsoft.EntityFrameworkCore;

namespace Atilen.Infrastructure.Persistence.Stores;

internal sealed class PilotRequestStore(AppDbContext db) : IPilotRequestStore
{
    public Task<PilotRequest?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.PilotRequests.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<IReadOnlyList<PilotRequest>> GetAllAsync(CancellationToken cancellationToken = default) =>
        await db.PilotRequests.AsNoTracking().OrderByDescending(r => r.CreatedAt).ToListAsync(cancellationToken);

    public Task<bool> HasOpenSinceAsync(string email, DateTimeOffset since, CancellationToken cancellationToken = default) =>
        db.PilotRequests.AnyAsync(r => r.Email == email && r.CreatedAt >= since
            && (r.Status == PilotRequestStatus.New || r.Status == PilotRequestStatus.Contacted), cancellationToken);

    public void Add(PilotRequest request) => db.PilotRequests.Add(request);

    public Task<int> PurgeBeforeAsync(DateTimeOffset before, CancellationToken cancellationToken = default) =>
        db.PilotRequests.Where(r => (r.HandledAt ?? r.CreatedAt) < before).ExecuteDeleteAsync(cancellationToken);
}
