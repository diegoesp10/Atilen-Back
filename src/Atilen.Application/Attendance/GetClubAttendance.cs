using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Licensing;
using Atilen.Application.Seasons;
using Atilen.Domain.Attendance;
using Atilen.Domain.Clubs;
using Atilen.Domain.Competitions;
using Atilen.Domain.Matches;
using Atilen.Domain.Teams;
using FluentValidation;

namespace Atilen.Application.Attendance;

public sealed record GetClubAttendanceQuery(Guid? TeamId) : IQuery<ClubAttendanceDto>;

internal sealed class GetClubAttendanceHandler(
    ICurrentUser currentUser,
    IClubStore clubs,
    ILicenseGate licenses,
    ITeamStore teams,
    IMatchStore matches,
    IOwnMatchStore ownMatches,
    ICompetitionStore competitions,
    ISeasonContext seasons,
    IMatchAttendanceStore attendances,
    TimeProvider clock) : IQueryHandler<GetClubAttendanceQuery, ClubAttendanceDto>
{
    public async Task<ClubAttendanceDto> Handle(GetClubAttendanceQuery query, CancellationToken cancellationToken)
    {
        var club = await ClubAttendance.LicensedClubAsync(currentUser, clubs, licenses, clock, cancellationToken);
        var seasonsOfTeams = await ClubAttendance.HomeSeasonsAsync(club, query.TeamId, teams, matches, competitions, seasons, cancellationToken);
        var own = await ClubAttendance.OwnInSeasonAsync(club, query.TeamId, ownMatches, seasons, cancellationToken);
        var all = await attendances.GetByClubAsync(club.Id, cancellationToken);
        var byMatch = all.ToDictionary(a => a.EventId);
        var clubTeams = seasonsOfTeams.ToDictionary(s => s.Team.Id, s => s.Team);
        // Un partido cancelado no se enseña, salvo que ya tuviera taquilla (se suspendió con la gente dentro).
        var listed = seasonsOfTeams
            .SelectMany(s => s.Matches
                .Select(m => (s.Team, Match: HomeFixture.Of(m), Attendance: byMatch.GetValueOrDefault(m.Id)))
                .Where(x => x.Match.Status != MatchStatus.Cancelled || x.Attendance?.IsRecorded == true))
            .Concat(own
                .Where(m => clubTeams.ContainsKey(m.TeamId))
                .Select(m => (Team: clubTeams[m.TeamId], Match: HomeFixture.Of(m), Attendance: byMatch.GetValueOrDefault(m.Id))))
            .ToList();
        var entries = await attendances.EntryTotalsAsync(
            listed.Where(x => x.Attendance is not null).Select(x => x.Attendance!.Id).ToList(), null, cancellationToken);
        var teamMap = await ClubAttendance.TeamsOfAsync(listed.Select(x => x.Match), teams, cancellationToken);
        var now = clock.GetUtcNow();

        var rows = listed
            .Select(x => ClubAttendance.Row(x.Team, x.Match, x.Attendance,
                x.Attendance is null ? AttendanceEntryTotals.None : entries.GetValueOrDefault(x.Attendance.Id, AttendanceEntryTotals.None), teamMap, now))
            .OrderByDescending(r => r.Match.KickoffAt)
            .ToList();
        // Los tipos y precios de la última taquilla de cualquier temporada: lo normal es que se repitan.
        var last = all.Where(a => a.Tickets.Count > 0).OrderByDescending(a => a.UpdatedAt).FirstOrDefault();

        return new ClubAttendanceDto(
            (await seasons.SelectedAsync(cancellationToken))?.Label,
            ClubAttendance.Currency,
            seasonsOfTeams.Select(ClubAttendance.TeamDto).ToList(),
            rows,
            last is null ? [] : last.Tickets.OrderBy(t => t.Order).Select(t => new TicketTypeDto(t.Name, t.PriceCents)).ToList());
    }
}
