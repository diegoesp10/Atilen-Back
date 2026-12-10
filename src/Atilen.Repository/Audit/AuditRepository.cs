using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Audit;

namespace Atilen.Repository.Audit;

public interface IAuditRepository
{
    Task<AuditLogDto> GetLogAsync(GetAuditLogQuery query, CancellationToken cancellationToken = default);
}

internal sealed class AuditRepository(IQueryHandler<GetAuditLogQuery, AuditLogDto> log) : IAuditRepository
{
    public Task<AuditLogDto> GetLogAsync(GetAuditLogQuery query, CancellationToken cancellationToken = default) =>
        log.Handle(query, cancellationToken);
}
