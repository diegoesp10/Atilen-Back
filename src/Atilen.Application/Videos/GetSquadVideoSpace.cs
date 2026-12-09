using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Licensing;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Squads;

namespace Atilen.Application.Videos;

// El espacio del equipo de una plantilla, para el cuerpo técnico que va a subir un vídeo.
public sealed record GetSquadVideoSpaceQuery(Guid SquadId) : IQuery<TeamStorageDto>;

internal sealed class GetSquadVideoSpaceHandler(
    ICurrentUser currentUser,
    ISquadStore squads,
    IClubStore clubs,
    ILicenseGate gate,
    ClubVideoSpace space,
    TimeProvider clock) : IQueryHandler<GetSquadVideoSpaceQuery, TeamStorageDto>
{
    public async Task<TeamStorageDto> Handle(GetSquadVideoSpaceQuery query, CancellationToken cancellationToken)
    {
        var squad = await Resolvers.SquadForStaffAsync(squads, currentUser, clubs, query.SquadId, clock, cancellationToken);
        var club = await clubs.GetByTeamAsync(squad.TeamId, cancellationToken)
            ?? throw new ConflictException(ErrorCode.VideoClubRequired);
        return await space.DescribeTeamAsync(club, await gate.EnsureForClubAsync(club, cancellationToken), squad.TeamId, cancellationToken);
    }
}
