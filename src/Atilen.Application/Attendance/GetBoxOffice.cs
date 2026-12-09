using Atilen.Application.Abstractions.Messaging;

namespace Atilen.Application.Attendance;

public sealed record GetBoxOfficeQuery(BoxOfficeKey Key, Guid? DeviceId) : IQuery<BoxOfficeDto>;

internal sealed class GetBoxOfficeHandler(BoxOfficeAccess access, BoxOfficeView view) : IQueryHandler<GetBoxOfficeQuery, BoxOfficeDto>
{
    public async Task<BoxOfficeDto> Handle(GetBoxOfficeQuery query, CancellationToken cancellationToken) =>
        await view.BuildAsync(await access.ResolveAsync(query.Key, cancellationToken), query.DeviceId, cancellationToken);
}
