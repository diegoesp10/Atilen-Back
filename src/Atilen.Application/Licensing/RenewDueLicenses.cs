using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Licensing;

namespace Atilen.Application.Licensing;

public sealed record RenewDueLicensesCommand : ICommand<int>;

// Renovaciones con la pasarela simulada: al llegar el día de renovación de una suscripción, la pasarela simulada genera
// en la cola el mismo aviso que mandaría Stripe (factura cobrada) y la cola lo aplica. Con Stripe no hace nada: cobra
// Stripe y avisa su webhook.
internal sealed class RenewDueLicensesHandler(
    ILicenseStore licenses,
    ILicensePaymentGateway gateway,
    IPaymentSimulator simulator,
    TimeProvider clock) : ICommandHandler<RenewDueLicensesCommand, int>
{
    public async Task<int> Handle(RenewDueLicensesCommand command, CancellationToken cancellationToken)
    {
        if (gateway.RenewsByWebhook || !simulator.Enabled) return 0;

        var today = SquadAccess.Today(clock);
        var renewed = 0;
        foreach (var license in await licenses.GetRenewingAsync(gateway.Provider, cancellationToken))
        {
            if (license.RenewsOn is not { } due || due > today) continue;
            await simulator.EmitAsync(license, SimulatedLicenseEvent.RenewalPaid, cancellationToken);
            renewed++;
        }
        return renewed;
    }
}
