using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Domain.Common;
using Atilen.Domain.Push;
using FluentValidation;

namespace Atilen.Application.Push;

public sealed record CheckPushDeviceCommand(string Endpoint, string Auth) : ICommand<PushDeviceCheckDto>;

internal sealed class CheckPushDeviceValidator : AbstractValidator<CheckPushDeviceCommand>
{
    public CheckPushDeviceValidator()
    {
        RuleFor(x => x.Endpoint).NotEmpty().MaximumLength(PushDevice.MaxEndpointLength);
        RuleFor(x => x.Auth).NotEmpty().MaximumLength(200);
    }
}

// Al entrar con una cuenta en un navegador que ya tenía las notificaciones activadas: si eran de otra cuenta, dejan de
// llegarle (quien tiene ahora el navegador es otra persona) y esta tiene que activarlas si las quiere.
internal sealed class CheckPushDeviceHandler(ICurrentUser currentUser, IPushDeviceStore devices, IUnitOfWork unitOfWork)
    : ICommandHandler<CheckPushDeviceCommand, PushDeviceCheckDto>
{
    public async Task<PushDeviceCheckDto> Handle(CheckPushDeviceCommand command, CancellationToken cancellationToken)
    {
        var userId = PushAccess.AccountOf(currentUser);
        var device = await devices.GetByEndpointAsync(command.Endpoint.Trim(), cancellationToken);
        if (device is null || !device.HasSecret(command.Auth)) return new PushDeviceCheckDto(PushDeviceState.Unknown, null);
        if (device.UserId == userId) return new PushDeviceCheckDto(PushDeviceState.Mine, device.Id);

        devices.Remove(device);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new PushDeviceCheckDto(PushDeviceState.Released, null);
    }
}
