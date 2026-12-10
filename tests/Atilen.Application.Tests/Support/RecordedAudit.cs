using Atilen.Application.Audit;
using Atilen.Domain.Audit;

namespace Atilen.Application.Tests.Support;

// El registro de actividad en memoria: guarda lo anotado para que la prueba compruebe qué se anotó. Lo que la aplicación
// anota con quien llama como autor sale aquí con un autor de prueba; el autor real lo resuelve AuditLog (tiene sus pruebas).
internal sealed class RecordedAudit(TimeProvider? clock = null) : IAuditLog
{
    public static readonly AuditActor Caller = new(AuditActorKind.System, null, "Quien llama");

    private readonly List<AuditEntry> _entries = [];

    public IReadOnlyList<AuditEntry> Entries => _entries;

    public Task RecordAsync(AuditAction action, string summary, Guid? clubId = null, string? detail = null, CancellationToken cancellationToken = default)
    {
        Record(action, Caller, summary, clubId, detail);
        return Task.CompletedTask;
    }

    public void Record(AuditAction action, AuditActor actor, string summary, Guid? clubId = null, string? detail = null) =>
        _entries.Add(AuditEntry.Record(action, actor, summary, clubId, detail, (clock ?? TimeProvider.System).GetUtcNow()));

    public Task RecordForAccountAsync(Guid userId, AuditAction action, string summary, CancellationToken cancellationToken = default)
    {
        Record(action, new AuditActor(AuditActorKind.System, userId, "Cuenta"), summary);
        return Task.CompletedTask;
    }
}
