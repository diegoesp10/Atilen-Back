using Atilen.Infrastructure.Email;
using MimeKit;

namespace Atilen.Application.Tests.PasswordReset;

// Falla con cada error de la lista, por orden, y después entrega.
internal sealed class FlakySender(params Exception[] failures) : IEmailSender
{
    public int Attempts { get; private set; }
    public bool Delivered { get; private set; }

    public Task SendAsync(MimeMessage message, CancellationToken cancellationToken)
    {
        if (Attempts++ < failures.Length) throw failures[Attempts - 1];
        Delivered = true;
        return Task.CompletedTask;
    }
}
