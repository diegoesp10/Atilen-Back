using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Abstractions.Push;
using Atilen.Application.Common;
using Atilen.Domain.Alerts;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Push;
using FluentValidation;
using Microsoft.Extensions.Options;

namespace Atilen.Application.Push;

public sealed record SetPushKindCommand(AlertKind Kind, bool Enabled) : ICommand<PushSettingsDto>;

internal sealed class SetPushKindValidator : AbstractValidator<SetPushKindCommand>
{
    public SetPushKindValidator()
    {
        RuleFor(x => x.Kind).IsInEnum().WithCatalogMessage(ErrorCode.PushKindInvalid);
    }
}

internal sealed class SetPushKindHandler(
    ICurrentUser currentUser, IPushDeviceStore devices, IPushSettingsStore settings, IPushSender sender, IOptions<PushOptions> options,
    IUnitOfWork unitOfWork) : ICommandHandler<SetPushKindCommand, PushSettingsDto>
{
    public async Task<PushSettingsDto> Handle(SetPushKindCommand command, CancellationToken cancellationToken)
    {
        var userId = PushAccess.AccountOf(currentUser);
        if (PushKinds.For(currentUser.AccountType).All(k => k.Kind != command.Kind)) throw new DomainException(ErrorCode.PushKindInvalid);

        var mine = await settings.GetByUserAsync(userId, cancellationToken);
        if (mine is null)
        {
            mine = PushSettings.For(userId);
            settings.Add(mine);
        }

        mine.Set(command.Kind, command.Enabled);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await PushAccess.SettingsAsync(userId, currentUser.AccountType, devices, settings, sender, options.Value, cancellationToken);
    }
}
