using Atilen.Domain.Follows;

namespace Atilen.Application.Tests.IndependentAccounts;

internal sealed class FollowStoreFake : IFollowStore
{
    public List<Follow> Items { get; } = [];

    public Task<Follow?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.FirstOrDefault(f => f.Id == id));

    public Task<IReadOnlyList<Follow>> GetByOwnerAsync(FollowOwner owner, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Follow>>(Items.Where(f => f.IsOwnedBy(owner)).ToList());

    public void Add(Follow follow) => Items.Add(follow);

    public void Remove(Follow follow) => Items.Remove(follow);
}
