using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Domain.Audit;
using Atilen.Domain.Common;

namespace Atilen.Application.Audit;

// Un cambio del administrador ya hecho (lo anota un middleware de la API tras cada escritura de /api/admin que sale
// bien): el resumen es el del endpoint y el detalle, el método, la ruta y sus valores.
public sealed record RecordAdminChangeCommand(string Summary, string Detail) : ICommand<bool>;

internal sealed class RecordAdminChangeHandler(ICurrentUser currentUser, IAuditLog audit, IUnitOfWork unitOfWork)
    : ICommandHandler<RecordAdminChangeCommand, bool>
{
    public async Task<bool> Handle(RecordAdminChangeCommand command, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAdmin) return false;
        audit.Record(AuditAction.AdminChange, new AuditActor(AuditActorKind.Admin, currentUser.UserId, AuditLog.AdminName), command.Summary, null, command.Detail);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return true;
    }
}
