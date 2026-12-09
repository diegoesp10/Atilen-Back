using Atilen.Application.Abstractions.Messaging;
using Atilen.Domain.Common;
using Atilen.Domain.Push;
using FluentValidation;

namespace Atilen.Application.Push;

public sealed record UnsubscribePushCommand(string Endpoint, string Auth) : ICommand<bool>;

internal sealed class UnsubscribePushValidator : AbstractValidator<UnsubscribePushCommand>
{
    public UnsubscribePushValidator()
    {
        RuleFor(x => x.Endpoint).NotEmpty().MaximumLength(PushDevice.MaxEndpointLength);
        RuleFor(x => x.Auth).NotEmpty().MaximumLength(200);
    }
}

// Sin sesión: al salir de la cuenta (el token puede haber caducado ya) o desde el propio navegador. Basta con tener la
// suscripción y su secreto.
internal sealed class UnsubscribePushHandler(IPushDeviceStore devices, IUnitOfWork unitOfWork) : ICommandHandler<UnsubscribePushCommand, bool>
{
    public async Task<bool> Handle(UnsubscribePushCommand command, CancellationToken cancellationToken)
    {
        var device = await devices.GetByEndpointAsync(command.Endpoint.Trim(), cancellationToken);
        if (device is null || !device.HasSecret(command.Auth)) return false;

        devices.Remove(device);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return true;
    }
}
