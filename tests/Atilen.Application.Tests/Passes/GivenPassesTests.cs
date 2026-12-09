using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Passes;
using Atilen.Domain.Passes;
using static Atilen.Application.Tests.Passes.MyPassesFixture;

namespace Atilen.Application.Tests.Passes;

// Los pases que ha dado cada cuenta: el técnico, los suyos; el club, todos los de sus equipos.
public class GivenPassesTests
{
    [Fact]
    public async Task A_coach_sees_the_passes_he_gave_with_who_redeemed_them_and_when()
    {
        var f = new MyPassesFixture();

        var given = await f.Handle<ListGivenPassesHandler, ListGivenPassesQuery, GivenPassesDto>(f.CoachUser, new());

        Assert.True(given.CanGive);
        Assert.Equal([f.ByCoachPending.Id, f.ByCoachRedeemed.Id], given.Passes.Select(p => p.Pass.Id));

        var redeemed = given.Passes.Single(p => p.Pass.Id == f.ByCoachRedeemed.Id);
        Assert.Equal(MatchPassStatus.Redeemed, redeemed.Pass.Status);
        Assert.Equal("Analista del Llanes (técnico)", redeemed.Pass.RedeemedBy);
        Assert.NotNull(redeemed.Pass.RedeemedAt);
        Assert.True(redeemed.Pass.IncludesSheet);
        Assert.False(redeemed.Pass.IncludesVideo);
        Assert.Equal("CD Vallobín", redeemed.TeamName);
        Assert.Equal(f.Played.Id, redeemed.Match.Id);
        Assert.Equal("Iván Prieto", redeemed.GivenByCoach);
        Assert.False(redeemed.Pass.CanRevoke);

        var pending = given.Passes.Single(p => p.Pass.Id == f.ByCoachPending.Id);
        Assert.Equal(MatchPassStatus.Pending, pending.Pass.Status);
        Assert.Null(pending.Pass.RedeemedBy);
        Assert.True(pending.Pass.CanRevoke);
    }

    [Fact]
    public async Task A_coach_who_left_the_squad_still_sees_his_passes_but_can_neither_revoke_them_nor_give_more()
    {
        var f = new MyPassesFixture();
        f.Squad.RemoveStaff(f.CoachId, Now.AddDays(-1));

        var given = await f.Handle<ListGivenPassesHandler, ListGivenPassesQuery, GivenPassesDto>(f.CoachUser, new());
        var giveable = await f.Handle<ListGiveableMatchesHandler, ListGiveableMatchesQuery, IReadOnlyList<GiveableSquadDto>>(f.CoachUser, new());

        Assert.False(given.CanGive);
        Assert.Equal(2, given.Passes.Count);
        Assert.All(given.Passes, p => Assert.False(p.Pass.CanRevoke));
        Assert.Empty(giveable);
    }

    [Fact]
    public async Task The_club_sees_every_pass_of_its_teams_with_who_gave_it()
    {
        var f = new MyPassesFixture();

        var given = await f.Handle<ListGivenPassesHandler, ListGivenPassesQuery, GivenPassesDto>(f.ClubUser, new());

        Assert.True(given.CanGive);
        Assert.Equal(
            [f.ByClubPaid.Id, f.ByCoachPending.Id, f.ByCoachRedeemed.Id, f.ByOtherCoach.Id],
            given.Passes.Select(p => p.Pass.Id));
        Assert.DoesNotContain(given.Passes, p => p.Pass.Id == f.RivalPass.Id);
        Assert.Null(given.Passes.Single(p => p.Pass.Id == f.ByClubPaid.Id).GivenByCoach);
        Assert.Equal("Marta Blanco", given.Passes.Single(p => p.Pass.Id == f.ByOtherCoach.Id).GivenByCoach);

        // Uno canjeado no se revoca, sea de pago o gratis; uno sin canjear, sí.
        Assert.False(given.Passes.Single(p => p.Pass.Id == f.ByClubPaid.Id).Pass.CanRevoke);
        Assert.False(given.Passes.Single(p => p.Pass.Id == f.ByCoachRedeemed.Id).Pass.CanRevoke);
        Assert.True(given.Passes.Single(p => p.Pass.Id == f.ByCoachPending.Id).Pass.CanRevoke);
    }

    [Fact]
    public async Task A_player_has_given_no_passes_and_cannot_give_any()
    {
        var f = new MyPassesFixture();
        var player = new User(AccountType.Player, PlayerId: Guid.NewGuid());

        var given = await f.Handle<ListGivenPassesHandler, ListGivenPassesQuery, GivenPassesDto>(player, new());
        var giveable = await f.Handle<ListGiveableMatchesHandler, ListGiveableMatchesQuery, IReadOnlyList<GiveableSquadDto>>(player, new());

        Assert.False(given.CanGive);
        Assert.Empty(given.Passes);
        Assert.Empty(giveable);
    }
}
