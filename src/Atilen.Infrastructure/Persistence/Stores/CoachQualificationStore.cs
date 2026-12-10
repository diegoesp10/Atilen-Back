using Atilen.Domain.Coaches;
using Microsoft.EntityFrameworkCore;

namespace Atilen.Infrastructure.Persistence.Stores;

internal sealed class CoachQualificationStore(AppDbContext db) : ICoachQualificationStore
{
    public Task<CoachQualification?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.CoachQualifications.FirstOrDefaultAsync(q => q.Id == id, cancellationToken);

    public async Task<IReadOnlyList<CoachQualification>> GetByCoachAsync(Guid coachId, CancellationToken cancellationToken = default) =>
        await db.CoachQualifications.Where(q => q.CoachId == coachId).ToListAsync(cancellationToken);

    public Task<int> CountByCoachAsync(Guid coachId, CancellationToken cancellationToken = default) =>
        db.CoachQualifications.CountAsync(q => q.CoachId == coachId, cancellationToken);

    public void Add(CoachQualification qualification) => db.CoachQualifications.Add(qualification);

    public void Remove(CoachQualification qualification) => db.CoachQualifications.Remove(qualification);
}
