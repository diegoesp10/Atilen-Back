using Atilen.Application.Common;
using Atilen.Application.Passes;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Passes;
using static Atilen.Application.Tests.Passes.MyPassesFixture;

namespace Atilen.Application.Tests.Passes;

// De qué partidos puede dar pases cada cuenta desde «Mis pases», con las reglas del acta interna.
public class GivePassTests
{
    [Fact]
    public async Task A_coach_can_give_passes_of_the_played_matches_of_his_squad_saying_what_each_one_has()
    {
        var f = new MyPassesFixture();

        var squads = await f.Handle<ListGiveableMatchesHandler, ListGiveableMatchesQuery, IReadOnlyList<GiveableSquadDto>>(f.CoachUser, new());

        var squad = Assert.Single(squads);
        Assert.Equal((f.Squad.Id, "CD Vallobín", "Liga", "2026/2027"), (squad.SquadId, squad.TeamName, squad.CompetitionName, squad.SeasonLabel));
        Assert.Equal([f.Played.Id, f.Earlier.Id], squad.Matches.Select(m => m.Match.Id));
        Assert.Equal((true, false), (squad.Matches[0].HasSheet, squad.Matches[0].HasVideo));
        Assert.Equal((false, true), (squad.Matches[1].HasSheet, squad.Matches[1].HasVideo));
    }

    [Fact]
    public async Task The_club_can_give_passes_of_its_own_squads_only()
    {
        var f = new MyPassesFixture();

        var squads = await f.Handle<ListGiveableMatchesHandler, ListGiveableMatchesQuery, IReadOnlyList<GiveableSquadDto>>(f.ClubUser, new());

        Assert.Equal([f.Squad.Id], squads.Select(s => s.SquadId));
    }

    [Fact]
    public async Task Generating_keeps_the_rules_of_the_internal_sheet_whoever_asks()
    {
        var f = new MyPassesFixture();

        var byCoach = await f.Create(f.CoachUser, f.Played, sheet: true);
        var byClub = await f.Create(f.ClubUser, f.Played, sheet: true);
        Assert.Equal(MatchPassStatus.Pending, byCoach.Status);
        Assert.Equal(f.CoachId, f.Added.Single(p => p.Id == byCoach.Id).CreatedByCoachId);
        Assert.Equal(f.Club.Id, f.Added.Single(p => p.Id == byClub.Id).CreatedByClubId);

        var notPlayed = await Assert.ThrowsAsync<ConflictException>(() => f.Create(f.CoachUser, f.Upcoming, sheet: true));
        Assert.Equal(ErrorCode.PassMatchNotPlayed, notPlayed.Code);
        var noVideo = await Assert.ThrowsAsync<ConflictException>(() => f.Create(f.CoachUser, f.Played, sheet: false, video: true));
        Assert.Equal(ErrorCode.PassNoVideo, noVideo.Code);
        var noSheet = await Assert.ThrowsAsync<ConflictException>(() => f.Create(f.CoachUser, f.Earlier, sheet: true));
        Assert.Equal(ErrorCode.PassNoSheet, noSheet.Code);

        var rivalClub = await Assert.ThrowsAsync<ForbiddenException>(() => f.Create(f.RivalClubUser, f.Played, sheet: true));
        Assert.Equal(ErrorCode.SquadManagersOnly, rivalClub.Code);
        f.Squad.RemoveStaff(f.CoachId, Now.AddDays(-1));
        var former = await Assert.ThrowsAsync<ForbiddenException>(() => f.Create(f.CoachUser, f.Played, sheet: true));
        Assert.Equal(ErrorCode.SquadManagersOnly, former.Code);
    }
}
