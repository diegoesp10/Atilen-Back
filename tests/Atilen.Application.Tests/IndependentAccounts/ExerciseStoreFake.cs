using Atilen.Domain.Trainings;

namespace Atilen.Application.Tests.IndependentAccounts;

internal sealed class ExerciseStoreFake : IExerciseStore
{
    public List<Exercise> Items { get; } = [];

    public Task<Exercise?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.FirstOrDefault(e => e.Id == id));

    public Task<IReadOnlyList<Exercise>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Exercise>>(Items.Where(e => ids.Contains(e.Id)).ToList());

    public Task<IReadOnlyList<Exercise>> GetBySquadAsync(Guid squadId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Exercise>>(Items.Where(e => e.SquadId == squadId).ToList());

    public Task<IReadOnlyList<Exercise>> GetByCoachAsync(Guid coachId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Exercise>>(Items.Where(e => e.CoachId == coachId).ToList());

    public void Add(Exercise exercise) => Items.Add(exercise);

    public Task RemoveAsync(Exercise exercise, CancellationToken cancellationToken = default)
    {
        Items.Remove(exercise);
        return Task.CompletedTask;
    }
}
