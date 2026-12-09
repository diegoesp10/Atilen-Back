using System.ComponentModel;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Abstractions.Push;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Push;
using FluentValidation;
using Microsoft.Extensions.Logging;

namespace Atilen.Application.Push;

public sealed record SendTestPushCommand(
    [property: Description("La suscripción de este navegador: la prueba solo va a él.")]
    string Endpoint) : ICommand<PushTestDto>;

internal sealed class SendTestPushValidator : AbstractValidator<SendTestPushCommand>
{
    public SendTestPushValidator()
    {
        RuleFor(x => x.Endpoint).NotEmpty().MaximumLength(PushDevice.MaxEndpointLength);
    }
}

internal sealed class SendTestPushHandler(
    ICurrentUser currentUser, IPushDeviceStore devices, IPushSender sender, IUnitOfWork unitOfWork, TimeProvider clock,
    ILogger<SendTestPushHandler> logger)
    : ICommandHandler<SendTestPushCommand, PushTestDto>
{
    public async Task<PushTestDto> Handle(SendTestPushCommand command, CancellationToken cancellationToken)
    {
        var userId = PushAccess.AccountOf(currentUser);
        if (!sender.IsConfigured) throw new DomainException(ErrorCode.PushNotConfigured);
        var device = await devices.GetByEndpointAsync(command.Endpoint.Trim(), cancellationToken);
        if (device is null || device.UserId != userId) throw new DomainException(ErrorCode.PushNoDevice);

        var now = clock.GetUtcNow();
        if (device.LastPushAt is { } last && now - last < PushAccess.TestCooldown) throw new DomainException(ErrorCode.PushTestTooSoon);

        var outcome = await PushAccess.SendAsync(sender, device, PushContent.Test(), clock, logger, cancellationToken);
        var removed = PushAccess.Apply(device, outcome, devices, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new PushTestDto(outcome == PushDelivery.Delivered, removed);
    }
}
