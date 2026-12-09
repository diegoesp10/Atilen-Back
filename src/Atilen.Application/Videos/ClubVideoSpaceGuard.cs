using Atilen.Application.Common;
using Atilen.Application.Licensing;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Squads;

namespace Atilen.Application.Videos;

// El club de un vídeo que se acaba de aceptar y el espacio de su equipo contando ya ese vídeo: con eso, quien lo guarda
// pone al día los avisos de espacio en el mismo guardado.
internal sealed record ClubVideoRoom(Club Club, TeamStorageDto SpaceAfter);

internal static class ClubVideoSpaceGuard
{
    // Antes de aceptar un vídeo de una plantilla: su equipo, con la licencia del club, tiene que tener sitio. Si no lo tiene,
    // se avisa al club (es quien puede ampliarlo, aunque suba su cuerpo técnico) antes de rechazarlo.
    public static async Task<ClubVideoRoom> EnsureRoomAsync(
        Squad squad, long sizeBytes, IClubStore clubs, ILicenseGate gate, ClubVideoSpace space, VideoStorageAlerts storageAlerts,
        IUnitOfWork unitOfWork, CancellationToken cancellationToken)
    {
        var club = await clubs.GetByTeamAsync(squad.TeamId, cancellationToken)
            ?? throw new ConflictException(ErrorCode.VideoClubRequired);
        return await EnsureRoomAsync(club, squad.TeamId, sizeBytes, gate, space, storageAlerts, unitOfWork, cancellationToken);
    }

    public static async Task<ClubVideoRoom> EnsureRoomAsync(
        Club club, Guid teamId, long sizeBytes, ILicenseGate gate, ClubVideoSpace space, VideoStorageAlerts storageAlerts, IUnitOfWork unitOfWork,
        CancellationToken cancellationToken)
    {
        var license = await gate.EnsureForClubAsync(club, cancellationToken);
        var team = await space.DescribeTeamAsync(club, license, teamId, cancellationToken);
        if (sizeBytes > team.FreeBytes)
        {
            await storageAlerts.RefusedAsync(club, team, sizeBytes, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            throw ClubVideoSpace.Full(sizeBytes, team);
        }
        return new ClubVideoRoom(club, ClubVideoSpace.With(team, sizeBytes));
    }
}
