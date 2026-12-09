using System.ComponentModel;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Abstractions.Push;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Push;
using FluentValidation;
using Microsoft.Extensions.Options;

namespace Atilen.Application.Push;

public sealed record SubscribePushCommand(
    [property: Description("PushSubscription.endpoint: la dirección del navegador en su servicio push (https).")]
    string Endpoint,
    [property: Description("PushSubscription.toJSON().keys.p256dh (base64url).")]
    string P256dh,
    [property: Description("PushSubscription.toJSON().keys.auth (base64url).")]
    string Auth,
    [property: Description("Navegador y sistema, para la lista de dispositivos (opcional, hasta 80 caracteres).")]
    string? Label = null) : ICommand<PushSettingsDto>;

internal sealed class SubscribePushValidator : AbstractValidator<SubscribePushCommand>
{
    public SubscribePushValidator()
    {
        RuleFor(x => x.Endpoint).NotEmpty().MaximumLength(PushDevice.MaxEndpointLength);
        RuleFor(x => x.P256dh).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Auth).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Label).MaximumLength(200);
    }
}

internal sealed class SubscribePushHandler(
    ICurrentUser currentUser, IPushDeviceStore devices, IPushSettingsStore settings, IPushSender sender, IOptions<PushOptions> options,
    IUnitOfWork unitOfWork, TimeProvider clock) : ICommandHandler<SubscribePushCommand, PushSettingsDto>
{
    public async Task<PushSettingsDto> Handle(SubscribePushCommand command, CancellationToken cancellationToken)
    {
        var userId = PushAccess.AccountOf(currentUser);
        if (!sender.IsConfigured) throw new DomainException(ErrorCode.PushNotConfigured);
        var endpoint = PushDevice.ValidEndpoint(command.Endpoint);
        if (!options.Value.IsAllowedHost(endpoint)) throw new DomainException(ErrorCode.PushServiceNotAllowed);

        var now = clock.GetUtcNow();
        var device = await devices.GetByEndpointAsync(endpoint, cancellationToken);
        if (device is null)
        {
            devices.Add(PushDevice.Subscribe(userId, endpoint, command.P256dh, command.Auth, command.Label, now));
        }
        else
        {
            // Las claves van con la suscripción: quien no tiene su secreto no es ese navegador y no puede quedársela.
            if (!device.HasSecret(command.Auth)) throw new DomainException(ErrorCode.PushSubscriptionInvalid);
            device.Relink(userId, command.P256dh, command.Auth, command.Label, now);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await PushAccess.SettingsAsync(userId, currentUser.AccountType, devices, settings, sender, options.Value, cancellationToken);
    }
}
