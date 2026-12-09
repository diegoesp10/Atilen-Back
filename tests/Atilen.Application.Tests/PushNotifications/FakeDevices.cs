using Atilen.Domain.Push;

namespace Atilen.Application.Tests.PushNotifications;

internal sealed class FakeDevices : IPushDeviceStore
{
    public List<PushDevice> All { get; } = [];
    // Perfil (club, jugador o técnico) → su cuenta.
    public Dictionary<Guid, Guid> Owners { get; } = [];

    public Task<PushDevice?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(All.FirstOrDefault(d => d.Id == id));

    public Task<PushDevice?> GetByEndpointAsync(string endpoint, CancellationToken cancellationToken = default) =>
        Task.FromResult(All.FirstOrDefault(d => d.Endpoint == endpoint));

    public Task<IReadOnlyList<PushDevice>> GetByUserAsync(Guid userId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<PushDevice>>(All.Where(d => d.UserId == userId).ToList());

    public Task<IReadOnlyList<PushDevice>> GetForRecipientAsync(Guid? clubId, Guid? playerId, Guid? coachId, CancellationToken cancellationToken = default)
    {
        var profile = clubId ?? playerId ?? coachId;
        return Task.FromResult<IReadOnlyList<PushDevice>>(
            profile is { } id && Owners.TryGetValue(id, out var user) ? All.Where(d => d.UserId == user).ToList() : []);
    }

    public void Add(PushDevice device) => All.Add(device);

    public void Remove(PushDevice device) => All.Remove(device);
}
