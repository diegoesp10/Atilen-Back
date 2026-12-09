using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Abstractions.Push;
using Microsoft.Extensions.Options;

namespace Atilen.Application.Push;

public sealed record GetPushConfigQuery : IQuery<PushConfigDto>;

internal sealed class GetPushConfigHandler(IPushSender sender, IOptions<PushOptions> options) : IQueryHandler<GetPushConfigQuery, PushConfigDto>
{
    public Task<PushConfigDto> Handle(GetPushConfigQuery query, CancellationToken cancellationToken) =>
        Task.FromResult(new PushConfigDto(sender.IsConfigured, sender.IsConfigured ? options.Value.PublicKey : null));
}
