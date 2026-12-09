using System.ComponentModel;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Push;
using FluentValidation;
using Microsoft.Extensions.Options;

namespace Atilen.Application.Push;

public sealed record RenewPushCommand(
    [property: Description("La suscripción anterior (pushsubscriptionchange: oldSubscription).")]
    string OldEndpoint,
    string OldAuth,
    string Endpoint,
    string P256dh,
    string Auth) : ICommand<bool>;

internal sealed class RenewPushValidator : AbstractValidator<RenewPushCommand>
{
    public RenewPushValidator()
    {
        RuleFor(x => x.OldEndpoint).NotEmpty().MaximumLength(PushDevice.MaxEndpointLength);
        RuleFor(x => x.OldAuth).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Endpoint).NotEmpty().MaximumLength(PushDevice.MaxEndpointLength);
        RuleFor(x => x.P256dh).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Auth).NotEmpty().MaximumLength(200);
    }
}

// Sin sesión: el navegador cambia la suscripción por su cuenta y su service worker avisa con la anterior y la nueva.
internal sealed class RenewPushHandler(IPushDeviceStore devices, IOptions<PushOptions> options, IUnitOfWork unitOfWork)
    : ICommandHandler<RenewPushCommand, bool>
{
    public async Task<bool> Handle(RenewPushCommand command, CancellationToken cancellationToken)
    {
        var device = await devices.GetByEndpointAsync(command.OldEndpoint.Trim(), cancellationToken);
        if (device is null || !device.HasSecret(command.OldAuth)) return false;

        var endpoint = PushDevice.ValidEndpoint(command.Endpoint);
        if (!options.Value.IsAllowedHost(endpoint)) throw new DomainException(ErrorCode.PushServiceNotAllowed);
        if (endpoint != device.Endpoint && await devices.GetByEndpointAsync(endpoint, cancellationToken) is not null)
        {
            // La nueva ya está registrada: sobra la anterior.
            devices.Remove(device);
        }
        else
        {
            device.Renew(endpoint, command.P256dh, command.Auth);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return true;
    }
}
