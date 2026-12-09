using Atilen.Domain.Alerts;
using Atilen.Domain.Push;

namespace Atilen.Application.Tests.PushNotifications;

// Los avisos en memoria; marcar como mandado cambia el aviso como lo haría la base.
internal sealed class FakeQueue : IPushQueue
{
    private static readonly System.Reflection.PropertyInfo Pushed = typeof(Alert).GetProperty(nameof(Alert.PushedAt))!;

    public List<Alert> Alerts { get; } = [];

    public Task<IReadOnlyList<Alert>> GetPendingAsync(DateTimeOffset since, int take, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Alert>>(Alerts
            .Where(a => a.PushedAt == null && a.SeenAt == null && a.ResolvedAt == null && a.CreatedAt >= since)
            .OrderBy(a => a.CreatedAt).Take(take).ToList());

    public Task<bool> ClaimAsync(Guid alertId, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var alert = Alerts.FirstOrDefault(a => a.Id == alertId && a.PushedAt == null);
        if (alert is null) return Task.FromResult(false);
        Pushed.SetValue(alert, now);
        return Task.FromResult(true);
    }

    public Task<int> SkipStaleAsync(DateTimeOffset before, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var stale = Alerts.Where(a => a.PushedAt == null && (a.CreatedAt < before || a.SeenAt != null || a.ResolvedAt != null)).ToList();
        foreach (var alert in stale) Pushed.SetValue(alert, now);
        return Task.FromResult(stale.Count);
    }
}
