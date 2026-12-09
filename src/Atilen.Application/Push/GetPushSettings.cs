using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Abstractions.Push;
using Atilen.Domain.Push;
using Microsoft.Extensions.Options;

namespace Atilen.Application.Push;

public sealed record GetPushSettingsQuery : IQuery<PushSettingsDto>;

internal sealed class GetPushSettingsHandler(
    ICurrentUser currentUser, IPushDeviceStore devices, IPushSettingsStore settings, IPushSender sender, IOptions<PushOptions> options)
    : IQueryHandler<GetPushSettingsQuery, PushSettingsDto>
{
    public Task<PushSettingsDto> Handle(GetPushSettingsQuery query, CancellationToken cancellationToken) =>
        PushAccess.SettingsAsync(PushAccess.AccountOf(currentUser), currentUser.AccountType, devices, settings, sender, options.Value, cancellationToken);
}
