using Atilen.Application.Abstractions.Alerts;
using Atilen.Application.Abstractions.Email;
using Atilen.Application.Abstractions.Messaging;

namespace Atilen.Application.Admin.Alerts;

// Encola el correo de un aviso al administrador (lo pide IAdminAlerts, que decide cuándo avisar para no repetirse).
// false si no ha salido: el correo sin configurar o la cola llena.
public sealed record SendAdminAlertCommand(string To, AdminAlert Alert, DateTimeOffset At) : ICommand<bool>;

internal sealed class SendAdminAlertHandler(IEmailOutbox outbox) : ICommandHandler<SendAdminAlertCommand, bool>
{
    public Task<bool> Handle(SendAdminAlertCommand command, CancellationToken cancellationToken)
    {
        if (!outbox.Available || string.IsNullOrWhiteSpace(command.To)) return Task.FromResult(false);
        var message = AdminAlertEmails.Build(command.To.Trim(), command.Alert, command.At, outbox.WebLink(command.Alert.LinkPath));
        return Task.FromResult(outbox.Enqueue(message));
    }
}
