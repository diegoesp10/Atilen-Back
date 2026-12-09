using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Licensing;
using Atilen.Domain.Attendance;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Teams;

namespace Atilen.Application.Attendance;

public sealed record DeleteMatchAttendanceCommand(Guid MatchId) : ICommand<MatchAttendanceDto>;

// Borrar la taquilla entera (lo apuntado, los toques de la puerta y su enlace). Abierta no se borra: primero se cierra.
internal sealed class DeleteMatchAttendanceHandler(
    ICurrentUser currentUser,
    IClubStore clubs,
    ILicenseGate licenses,
    ITeamStore teams,
    HomeFixtures fixtures,
    IMatchAttendanceStore attendances,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<DeleteMatchAttendanceCommand, MatchAttendanceDto>
{
    public async Task<MatchAttendanceDto> Handle(DeleteMatchAttendanceCommand command, CancellationToken cancellationToken)
    {
        var club = await ClubAttendance.LicensedClubAsync(currentUser, clubs, licenses, clock, cancellationToken);
        var (match, teamId) = await fixtures.OfClubAsync(club, command.MatchId, cancellationToken);

        if (await attendances.GetAsync(club.Id, match.Id, cancellationToken) is { } attendance)
        {
            if (attendance.IsOpen) throw new ConflictException(ErrorCode.AttendanceBoxOfficeOpen);
            teamId = attendance.TeamId;
            attendances.Remove(attendance);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        return await ClubAttendance.RowAsync(match, teamId, null, attendances, teams, clock, cancellationToken);
    }
}
