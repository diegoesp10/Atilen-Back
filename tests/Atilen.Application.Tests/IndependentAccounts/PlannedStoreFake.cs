using Atilen.Domain.Trainings;

namespace Atilen.Application.Tests.IndependentAccounts;

internal sealed class PlannedStoreFake : IPlannedSessionStore
{
    public List<PlannedSession> Items { get; } = [];

    public Task<PlannedSession?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.FirstOrDefault(s => s.Id == id));

    public Task<IReadOnlyList<PlannedSession>> GetByCoachAsync(Guid coachId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<PlannedSession>>(Items.Where(s => s.CoachId == coachId && s.StartsAt >= from && s.StartsAt < to).ToList());

    public void Add(PlannedSession session) => Items.Add(session);

    public void Remove(PlannedSession session) => Items.Remove(session);
}
