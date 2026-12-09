using Atilen.Application.Abstractions.Messaging;

namespace Atilen.Application.Licensing;

public sealed record HandleLicenseWebhookCommand(string Payload, string? Signature) : ICommand<bool>;

// Aviso de la pasarela (webhook de Stripe): se comprueba la firma y se guarda en la cola de eventos; lo aplica después
// el proceso de la cola, con reintentos. Así Stripe recibe su respuesta enseguida y un fallo al aplicarlo no lo pierde.
internal sealed class HandleLicenseWebhookHandler(
    ILicensePaymentGateway gateway,
    IPaymentEventInbox inbox,
    IPaymentEventSignal signal) : ICommandHandler<HandleLicenseWebhookCommand, bool>
{
    public async Task<bool> Handle(HandleLicenseWebhookCommand command, CancellationToken cancellationToken)
    {
        var received = gateway.ReadWebhook(command.Payload, command.Signature);
        var added = await inbox.AddAsync(new PaymentEventInput(gateway.Provider, received.ExternalId, received.Type, command.Payload, null), cancellationToken);
        if (added) signal.Signal();
        return added;
    }
}
