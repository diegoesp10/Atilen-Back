using Atilen.Application.Abstractions.Email;
using Atilen.Application.Abstractions.Messaging;

namespace Atilen.Application.Backups;

public enum BackupFailureKind
{
    Backup,
    RestoreTest,
}

// Aviso por correo al administrador de que ha fallado una copia de seguridad o su prueba de restauración (lo piden los
// trabajos de copias, que deciden cuándo avisar para no mandar uno por ejecución). false si no ha salido: el correo sin
// configurar o la cola llena.
public sealed record NotifyBackupFailureCommand(string To, BackupFailureKind Kind, DateTimeOffset At, IReadOnlyList<string> Errors) : ICommand<bool>;

internal sealed class NotifyBackupFailureHandler(IEmailOutbox outbox) : ICommandHandler<NotifyBackupFailureCommand, bool>
{
    public const string JobsPath = "/jobs";

    public Task<bool> Handle(NotifyBackupFailureCommand command, CancellationToken cancellationToken)
    {
        if (!outbox.Available || string.IsNullOrWhiteSpace(command.To)) return Task.FromResult(false);
        var message = BackupEmails.Failed(command.To.Trim(), command.Kind, command.At, command.Errors, outbox.WebLink(JobsPath));
        return Task.FromResult(outbox.Enqueue(message));
    }
}
