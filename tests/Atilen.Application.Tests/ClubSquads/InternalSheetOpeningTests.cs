using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Matches;
using static Atilen.Application.Tests.ClubSquads.ClubSquadFixture;

namespace Atilen.Application.Tests.ClubSquads;

// El acta interna se abre a la hora del partido, sin esperar al resultado (Diego, 11-12-2026): se va rellenando mientras
// se juega. Antes, el cuerpo técnico sabe a qué hora se abre, para prepararla en el móvil si en el campo no hay cobertura.
public class InternalSheetOpeningTests
{
    [Fact]
    public async Task Before_kickoff_the_staff_sees_when_it_opens_but_cannot_write_yet()
    {
        var f = new ClubSquadFixture();
        var player = f.Squad.ActivePlayers.Single();

        var staff = await f.Sheet(f.CoachUser).Handle(new(f.Squad.Id, f.Upcoming.Id), default);
        Assert.False(staff.CanEdit);
        Assert.Equal(f.Upcoming.KickoffAt, staff.OpensAt);
        // El club solo la lee: no la prepara.
        Assert.Null((await f.Sheet(f.ClubUser).Handle(new(f.Squad.Id, f.Upcoming.Id), default)).OpensAt);

        var refused = await Assert.ThrowsAsync<DomainException>(() =>
            f.Record(f.CoachUser).Handle(new(f.Squad.Id, f.Upcoming.Id, [Line(player.Id)]), default));
        Assert.Equal(ErrorCode.SheetMatchNotStarted, refused.Code);
        Assert.Empty(f.Performances);
    }

    [Fact]
    public async Task From_kickoff_the_staff_writes_it_without_the_result_and_the_rating_waits()
    {
        var f = new ClubSquadFixture();
        var player = f.Squad.ActivePlayers.Single();
        var live = Match.Schedule(f.Played.SeasonId, 3, f.Team.Id, f.Rival.Id, Now.AddMinutes(-30), null, null);
        f.Earlier.Add(live);

        var open = await f.Sheet(f.CoachUser).Handle(new(f.Squad.Id, live.Id), default);
        Assert.True(open.CanEdit);
        Assert.Null(open.OpensAt);
        Assert.Equal(MatchStatus.Scheduled, open.Match.Status);

        var saved = await f.Record(f.CoachUser).Handle(new(f.Squad.Id, live.Id, [Line(player.Id) with { Goals = 2 }]), default);

        var line = Assert.Single(f.Performances);
        Assert.Equal(2, line.Goals);
        Assert.Null(line.Rating);
        Assert.Null(Assert.Single(saved.Entries).Performance?.Rating);
    }
}
