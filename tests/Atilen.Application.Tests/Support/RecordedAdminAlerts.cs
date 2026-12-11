using Atilen.Application.Abstractions.Alerts;

namespace Atilen.Application.Tests.Support;

// Los avisos al administrador que pide la prueba, en orden (y las claves rearmadas), sin mandar nada.
internal sealed class RecordedAdminAlerts : IAdminAlerts
{
    public List<AdminAlert> Raised { get; } = [];
    public List<string> Resolved { get; } = [];

    public Task RaiseAsync(AdminAlert alert, CancellationToken cancellationToken)
    {
        lock (Raised) Raised.Add(alert);
        return Task.CompletedTask;
    }

    public Task ResolveAsync(string key, CancellationToken cancellationToken)
    {
        lock (Resolved) Resolved.Add(key);
        return Task.CompletedTask;
    }
}
