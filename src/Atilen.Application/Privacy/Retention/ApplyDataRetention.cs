using Atilen.Application.Abstractions.Messaging;
using Atilen.Domain.Audit;

namespace Atilen.Application.Privacy.Retention;

// Lo que se borra solo al cumplir su plazo de conservación (política de privacidad, apartado 11): de momento, el registro
// de actividad caducado (2 años; lo de las bajas, 5).
public sealed record ApplyDataRetentionCommand : ICommand<DataRetentionApplied>;

public sealed record DataRetentionApplied(int AuditEntriesPurged);

internal sealed class ApplyDataRetentionHandler(IAuditStore audit, TimeProvider clock) : ICommandHandler<ApplyDataRetentionCommand, DataRetentionApplied>
{
    public async Task<DataRetentionApplied> Handle(ApplyDataRetentionCommand command, CancellationToken cancellationToken) =>
        new(await audit.PurgeExpiredAsync(clock.GetUtcNow(), cancellationToken));
}
