using Atilen.Domain.Push;

namespace Atilen.Application.Tests.PushNotifications;

internal sealed class FakeSettings : IPushSettingsStore
{
    private readonly List<PushSettings> _all = [];

    public Task<PushSettings?> GetByUserAsync(Guid userId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_all.FirstOrDefault(s => s.UserId == userId));

    public void Add(PushSettings settings) => _all.Add(settings);
}
