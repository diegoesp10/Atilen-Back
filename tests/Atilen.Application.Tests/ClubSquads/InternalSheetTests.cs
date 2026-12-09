using Atilen.Application.Common;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Squads;
using Atilen.Domain.Trainings;
using static Atilen.Application.Tests.ClubSquads.ClubSquadFixture;

namespace Atilen.Application.Tests.ClubSquads;

// El acta interna: la apunta el cuerpo técnico en su nombre, el club la lee sin tocarla y otro club ni la apunta.
public class InternalSheetTests
{
    [Fact]
    public async Task The_staff_records_the_internal_sheet_in_its_own_name()
    {
        var f = new ClubSquadFixture();
        var player = f.Squad.ActivePlayers.Single();

        var sheet = await f.Record(f.CoachUser).Handle(new(f.Squad.Id, f.Played.Id, [Line(player.Id)]), default);

        Assert.True(sheet.CanEdit);
        var line = Assert.Single(f.Performances);
        Assert.Equal(f.Coach.Id, line.RecordedByCoachId);
        Assert.Null(line.RecordedByClubId);
        Assert.Equal(1, f.Saves);
    }

    [Fact]
    public async Task The_club_reads_the_internal_sheet_of_its_team_but_cannot_record_it()
    {
        var f = new ClubSquadFixture();
        var player = f.Squad.ActivePlayers.Single();

        var error = await Assert.ThrowsAsync<ForbiddenException>(() =>
            f.Record(f.ClubUser).Handle(new(f.Squad.Id, f.Played.Id, [Line(player.Id)]), default));

        Assert.Equal(ErrorCode.SquadClubReadOnly, error.Code);
        Assert.Empty(f.Performances);
        Assert.Equal(0, f.Saves);

        // Lo que apunta el cuerpo técnico, el club lo ve entero, pero sin poder tocarlo.
        await f.Record(f.CoachUser).Handle(new(f.Squad.Id, f.Played.Id, [Line(player.Id)]), default);
        var seen = await f.Sheet(f.ClubUser).Handle(new(f.Squad.Id, f.Played.Id), default);

        Assert.False(seen.CanEdit);
        Assert.NotNull(Assert.Single(seen.Entries).Performance);
    }

    [Fact]
    public async Task The_internal_sheet_says_who_was_called_up_for_the_match()
    {
        var withoutCallUp = new ClubSquadFixture();
        var player = withoutCallUp.Squad.ActivePlayers.Single();
        var plain = await withoutCallUp.Record(withoutCallUp.CoachUser).Handle(new(withoutCallUp.Squad.Id, withoutCallUp.Played.Id, [Line(player.Id)]), default);

        var f = new ClubSquadFixture();
        var called = f.Squad.ActivePlayers.Single();
        var before = f.Played.KickoffAt.AddDays(-1);
        var callUp = MatchCallUp.Draft(f.Squad, f.Played, SquadEditor.Coach(f.Coach.Id), before);
        callUp.Arrange(f.Squad, 18, new HashSet<Guid> { called.Id }, null, null, null, null, before);
        f.CallUps.Add(callUp);
        var sheet = await f.Record(f.CoachUser).Handle(new(f.Squad.Id, f.Played.Id, [Line(called.Id)]), default);

        Assert.False(plain.HasCallUp);
        Assert.False(Assert.Single(plain.Entries).CalledUp);
        Assert.True(sheet.HasCallUp);
        Assert.True(Assert.Single(sheet.Entries).CalledUp);
    }

    [Fact]
    public async Task Another_club_cannot_record_the_internal_sheet()
    {
        var f = new ClubSquadFixture();
        var other = Club.Register(Guid.NewGuid(), "Real Titánico", Now);
        other.AddTeam(f.Rival.Id, Now);
        f.OtherClubs.Add(other);

        var error = await Assert.ThrowsAsync<ForbiddenException>(() =>
            f.Record(new User(ClubId: other.Id, UserId: other.UserId)).Handle(new(f.Squad.Id, f.Played.Id, [Line(f.Squad.ActivePlayers.Single().Id)]), default));

        Assert.Equal(ErrorCode.SquadStaffOnly, error.Code);
        Assert.Empty(f.Performances);
    }
}
