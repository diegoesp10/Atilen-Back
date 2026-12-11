using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Audit;
using Atilen.Application.Common;
using Atilen.Domain.Audit;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;

namespace Atilen.Application.Auth.Passkeys;

// Ese dispositivo deja de entrar con huella o cara (en él se puede seguir entrando con la contraseña). Las sesiones que
// ya tenga abiertas siguen: para cerrarlas, cambiar la contraseña.
public sealed record DeletePasskeyCommand(string Id) : ICommand<bool>;

internal sealed class DeletePasskeyHandler(ICurrentUser currentUser, IPasskeys passkeys, IAuditLog audit, IUnitOfWork unitOfWork)
    : ICommandHandler<DeletePasskeyCommand, bool>
{
    public async Task<bool> Handle(DeletePasskeyCommand command, CancellationToken cancellationToken)
    {
        var userId = PasskeyAccess.AccountOf(currentUser);
        var removed = await passkeys.RemoveAsync(userId, command.Id, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.AuthPasskeyNotFound);

        await audit.RecordAsync(AuditAction.PasskeyRemoved, $"Dispositivo quitado de los que entran con huella o cara: «{removed.Name}»", cancellationToken: cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return true;
    }
}
