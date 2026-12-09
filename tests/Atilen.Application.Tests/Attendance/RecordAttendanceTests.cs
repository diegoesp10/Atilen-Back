using Atilen.Application.Common;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;

namespace Atilen.Application.Tests.Attendance;

// Taquilla: la cuenta de club, con su licencia vigente, apunta cuánta gente vino a cada partido en casa de sus equipos y qué
// entradas vendió; fuera no hay taquilla y nadie más la ve.
// Apuntarla a mano, volver a apuntarla y borrarla.
public class RecordAttendanceTests
{
    [Fact]
    public async Task The_club_records_a_home_match_by_hand_with_each_ticket_type_and_the_people_without_one()
    {
        var f = new AttendanceFixture();

        var row = await f.Record(f.ClubUser).Handle(new(f.Played.Id, 60,
            [new(null, "General", 500, 120), new(null, "Socios", 300, 50)], "  Día de lluvia ", null), default);

        Assert.Equal((f.Team.Id, true, true, false), (row.TeamId, row.Started, row.Recorded, row.IsOpen));
        Assert.Equal((230, 60, 170, 75_000L), (row.Spectators, row.FreeEntries, row.TicketsSold, row.RevenueCents));
        Assert.Equal([("General", 500, 120, 60_000L), ("Socios", 300, 50, 15_000L)], row.Tickets.Select(t => (t.Name, t.PriceCents, t.Sold, t.AmountCents)));
        Assert.Equal("Día de lluvia", row.Notes);
        var saved = Assert.Single(f.Attendances.Items);
        Assert.Equal((f.Club.Id, f.Team.Id, f.Played.Id), (saved.ClubId, saved.TeamId, saved.MatchId));
        Assert.True(saved.IsRecorded);
        Assert.Null(saved.OpenedAt);
        Assert.Equal(1, f.Saves);
    }

    [Fact]
    public async Task Recording_it_again_replaces_its_lines()
    {
        var f = new AttendanceFixture();
        await f.Record(f.ClubUser).Handle(new(f.Played.Id, 60, [new(null, "General", 500, 120), new(null, "Socios", 300, 50)], null, null), default);
        var first = f.Attendances.Items.Single();

        var row = await f.Record(f.ClubUser).Handle(new(f.Played.Id, 5, [new(null, "Invitaciones", 0, 10)], null, null), default);

        Assert.Same(first, Assert.Single(f.Attendances.Items));
        Assert.Equal([("Invitaciones", 0, 10)], row.Tickets.Select(t => (t.Name, t.PriceCents, t.Sold)));
        Assert.Equal((15, 5, 10, 0L), (row.Spectators, row.FreeEntries, row.TicketsSold, row.RevenueCents));
        Assert.Equal(["Invitaciones"], first.Tickets.Select(t => t.Name));
        Assert.Equal(2, f.Saves);
    }

    [Fact]
    public async Task Two_ticket_types_with_the_same_name_are_refused_whatever_the_case()
    {
        var f = new AttendanceFixture();

        var error = await Assert.ThrowsAsync<DomainException>(() =>
            f.Record(f.ClubUser).Handle(new(f.Played.Id, 0, [new(null, "General", 500, 80), new(null, " general ", 400, 20)], null, null), default));

        Assert.Equal(ErrorCode.AttendanceDuplicateTicket, error.Code);
        Assert.Empty(f.Attendances.Items);
        Assert.Equal(0, f.Saves);
    }

    [Fact]
    public async Task It_is_recorded_from_the_match_day_on_and_never_for_a_cancelled_match()
    {
        var f = new AttendanceFixture();

        var future = await Assert.ThrowsAsync<ConflictException>(() => f.Record(f.ClubUser).Handle(new(f.Upcoming.Id, 100, [], null, null), default));
        var cancelled = await Assert.ThrowsAsync<ConflictException>(() => f.Record(f.ClubUser).Handle(new(f.Cancelled.Id, 100, [], null, null), default));

        Assert.Equal(ErrorCode.AttendanceMatchNotStarted, future.Code);
        Assert.Equal(ErrorCode.AttendanceMatchNotStarted, cancelled.Code);
        Assert.Equal(0, f.Saves);

        // El día del partido, aunque todavía no haya empezado: la gente entra antes del saque.
        var today = await f.Record(f.ClubUser).Handle(new(f.Today.Id, 80, [], null, null), default);
        Assert.Equal((false, true, 80), (today.Started, today.Recorded, today.Spectators));
    }

    [Fact]
    public async Task An_away_match_has_no_ticket_office()
    {
        var f = new AttendanceFixture();

        var record = await Assert.ThrowsAsync<ConflictException>(() => f.Record(f.ClubUser).Handle(new(f.Away.Id, 40, [], null, null), default));
        var delete = await Assert.ThrowsAsync<ConflictException>(() => f.Delete(f.ClubUser).Handle(new(f.Away.Id), default));

        Assert.All(new[] { record, delete }, e => Assert.Equal(ErrorCode.AttendanceAwayMatch, e.Code));
        Assert.DoesNotContain((await f.Get(f.ClubUser).Handle(new(null), default)).Matches, m => m.MatchId == f.Away.Id);
        Assert.Equal(0, f.Saves);
    }

    [Fact]
    public async Task A_match_or_team_of_another_club_is_refused()
    {
        var f = new AttendanceFixture();

        var foreign = await Assert.ThrowsAsync<ForbiddenException>(() => f.Record(f.ClubUser).Handle(new(f.Foreign.Id, 100, [], null, null), default));
        var rivalList = await Assert.ThrowsAsync<ForbiddenException>(() => f.Get(f.ClubUser).Handle(new(f.Rival.Id), default));
        var foreignDelete = await Assert.ThrowsAsync<ForbiddenException>(() => f.Delete(f.ClubUser).Handle(new(f.Foreign.Id), default));

        Assert.All(new[] { foreign, rivalList, foreignDelete }, e => Assert.Equal(ErrorCode.ClubTeamNotLinked, e.Code));
        Assert.Empty(f.Attendances.Items);
        Assert.Equal(0, f.Saves);
    }

    [Fact]
    public async Task Deleting_the_attendance_leaves_the_match_unrecorded()
    {
        var f = new AttendanceFixture();
        await f.Record(f.ClubUser).Handle(new(f.Played.Id, 110, [new(null, "General", 500, 120)], null, null), default);

        var row = await f.Delete(f.ClubUser).Handle(new(f.Played.Id), default);

        Assert.Equal((false, (int?)null, 0, 0L), (row.Recorded, row.Spectators, row.TicketsSold, row.RevenueCents));
        Assert.Empty(f.Attendances.Items);
        Assert.Equal(2, f.Saves);
        Assert.False((await f.Get(f.ClubUser).Handle(new(null), default)).Matches.Single(m => m.MatchId == f.Played.Id).Recorded);

        // Sin taquilla apuntada no hay nada que borrar ni que guardar.
        await f.Delete(f.ClubUser).Handle(new(f.Played.Id), default);
        Assert.Equal(2, f.Saves);
    }
}
