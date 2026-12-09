using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Matches;
using Atilen.Domain.Performances;
using Atilen.Domain.Squads;
using static Atilen.Application.Tests.ClubSquads.ClubSquadFixture;

namespace Atilen.Application.Tests.ClubSquads;

// Los sancionados en el acta interna: no juegan el partido que cumplen, pero su línea ya guardada se conserva.
public class SuspendedPlayerSheetTests
{
    [Fact]
    public async Task A_player_suspended_for_the_match_cannot_go_in_its_sheet_as_played()
    {
        var f = new ClubSquadFixture();
        var player = f.Squad.ActivePlayers.Single();
        // Le expulsaron en el partido anterior: le toca cumplir en el que ya se jugó.
        var before = Match.Schedule(f.Played.SeasonId, 1, f.Team.Id, f.Rival.Id, Now.AddDays(-9), null, null);
        before.RecordResult(0, 1, Now.AddDays(-9).AddHours(2));
        f.Earlier.Add(before);
        f.Performances.Add(PlayerMatchPerformance.Record(f.Squad, player, before, SquadEditor.Coach(f.Coach.Id), Stats(redCard: true), Now));

        var error = await Assert.ThrowsAsync<DomainException>(() => f.Record(f.CoachUser).Handle(new(f.Squad.Id, f.Played.Id, [Line(player.Id)]), default));

        Assert.Equal(ErrorCode.SheetPlayerSuspended, error.Code);
        Assert.Equal(["Pelayo Fernández", "roja directa en la jornada 1"], error.Args.OfType<string>());
        Assert.DoesNotContain(f.Performances, p => p.MatchId == f.Played.Id);
        Assert.Equal(0, f.Saves);
    }

    [Fact]
    public async Task The_line_a_suspended_player_already_had_is_kept_so_the_sheet_can_still_be_edited()
    {
        var f = new ClubSquadFixture();
        var player = f.Squad.ActivePlayers.Single();
        // Su línea se guardó antes de saberse la sanción (la roja llegó luego con el acta del partido anterior).
        f.Performances.Add(PlayerMatchPerformance.Record(f.Squad, player, f.Played, SquadEditor.Coach(f.Coach.Id), Stats(), Now));
        var before = Match.Schedule(f.Played.SeasonId, 1, f.Team.Id, f.Rival.Id, Now.AddDays(-9), null, null);
        before.RecordResult(0, 1, Now.AddDays(-9).AddHours(2));
        f.Earlier.Add(before);
        f.Performances.Add(PlayerMatchPerformance.Record(f.Squad, player, before, SquadEditor.Coach(f.Coach.Id), Stats(redCard: true), Now));

        var sheet = await f.Record(f.CoachUser).Handle(new(f.Squad.Id, f.Played.Id, [Line(player.Id)]), default);

        var entry = sheet.Entries.Single();
        Assert.Equal((true, "Roja directa en la jornada 1"), (entry.Suspended, entry.Suspension?.Reason));
        Assert.NotNull(entry.Performance);
    }

    private static PerformanceStats Stats(bool redCard = false) => new(true, 60, 0, 0, 0, 0, 0, 0, 0, 0, 0, redCard, null);
}
