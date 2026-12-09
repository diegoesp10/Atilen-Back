using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Abstractions.Push;
using Atilen.Application.Common;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Push;
using Microsoft.Extensions.Options;

namespace Atilen.Application.Push;

public sealed record RemovePushDeviceCommand(Guid DeviceId) : ICommand<PushSettingsDto>;

internal sealed class RemovePushDeviceHandler(
    ICurrentUser currentUser, IPushDeviceStore devices, IPushSettingsStore settings, IPushSender sender, IOptions<PushOptions> options,
    IUnitOfWork unitOfWork) : ICommandHandler<RemovePushDeviceCommand, PushSettingsDto>
{
    public async Task<PushSettingsDto> Handle(RemovePushDeviceCommand command, CancellationToken cancellationToken)
    {
        var userId = PushAccess.AccountOf(currentUser);
        var device = await devices.GetByIdAsync(command.DeviceId, cancellationToken);
        if (device is null || device.UserId != userId) throw new NotFoundException(ErrorCode.PushDeviceNotFound);

        devices.Remove(device);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await PushAccess.SettingsAsync(userId, currentUser.AccountType, devices, settings, sender, options.Value, cancellationToken);
    }
}
