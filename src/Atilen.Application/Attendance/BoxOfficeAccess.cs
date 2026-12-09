using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Common;
using Atilen.Application.Licensing;
using Atilen.Domain.Attendance;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;

namespace Atilen.Application.Attendance;

internal sealed record BoxOfficeTarget(Club Club, HomeFixture Match, Guid TeamId, MatchAttendance? Attendance, bool ByDoor);

internal sealed class BoxOfficeAccess(
    ICurrentUser currentUser,
    IClubStore clubs,
    ILicenseGate licenses,
    HomeFixtures fixtures,
    IMatchAttendanceStore attendances,
    TimeProvider clock)
{
    public async Task<BoxOfficeTarget> ResolveAsync(BoxOfficeKey key, CancellationToken cancellationToken) => key switch
    {
        BoxOfficeKey.OfClub club => await OfClubAsync(club.MatchId, cancellationToken),
        BoxOfficeKey.OfDoor door => await OfDoorAsync(door.Token, cancellationToken),
        _ => throw new ArgumentOutOfRangeException(nameof(key)),
    };

    // La cuenta del club, con su licencia, y solo para los partidos en casa de sus equipos (de liga o propios).
    private async Task<BoxOfficeTarget> OfClubAsync(Guid matchId, CancellationToken cancellationToken)
    {
        var club = await ClubAttendance.LicensedClubAsync(currentUser, clubs, licenses, clock, cancellationToken);
        var (match, teamId) = await fixtures.OfClubAsync(club, matchId, cancellationToken);
        return new(club, match, teamId, await attendances.GetAsync(club.Id, match.Id, cancellationToken), ByDoor: false);
    }

    // Con el enlace de la puerta, sin cuenta: solo esa taquilla, mientras el club no lo quite, tenga su licencia, siga con el
    // equipo y no haya pasado el día siguiente al del partido. Cualquier otro caso es un enlace que no vale, sin más detalle.
    private async Task<BoxOfficeTarget> OfDoorAsync(string token, CancellationToken cancellationToken)
    {
        var code = (token ?? string.Empty).Trim().ToUpperInvariant();
        var attendance = code.Length == MatchAttendance.DoorTokenLength ? await attendances.GetByDoorTokenAsync(code, cancellationToken) : null;
        var match = attendance is null ? null : await fixtures.FindAsync(attendance.EventId, cancellationToken);
        var club = attendance is null ? null : await clubs.GetByIdAsync(attendance.ClubId, cancellationToken);
        if (attendance is null || match is null || club is null
            || match.HomeTeamId != attendance.TeamId
            || club.Teams.All(t => t.TeamId != attendance.TeamId)
            || SpainTime.Today(clock.GetUtcNow()) > MatchAttendance.DoorLinkLastDay(match.KickoffAt))
            throw new NotFoundException(ErrorCode.AttendanceDoorLinkInvalid);

        await ClubAttendance.EnsureLicensedAsync(club, licenses, clock, cancellationToken);
        return new(club, match, attendance.TeamId, attendance, ByDoor: true);
    }
}
