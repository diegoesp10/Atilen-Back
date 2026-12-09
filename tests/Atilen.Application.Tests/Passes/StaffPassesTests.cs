using Atilen.Application.Common;
using Atilen.Application.Passes;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Passes;
using static Atilen.Application.Tests.Passes.MyPassesFixture;

namespace Atilen.Application.Tests.Passes;

// El resto del cuerpo técnico ve los pases; darlos y revocarlos es del primer entrenador y del club.
public class StaffPassesTests
{
    // El resto del cuerpo técnico (aquí, la segunda entrenadora) ve los pases del partido, pero darlos y revocarlos es del
    // primer entrenador y del club.
    [Fact]
    public async Task The_rest_of_the_staff_sees_the_passes_of_a_match_but_only_the_head_coach_and_the_club_give_or_revoke_them()
    {
        var f = new MyPassesFixture();

        var second = await f.List(f.AssistantUser);
        var head = await f.List(f.CoachUser);
        var club = await f.List(f.ClubUser);

        Assert.Equal((false, true, true), (second.CanGive, head.CanGive, club.CanGive));
        Assert.Equal(head.Passes.Select(p => p.Id), second.Passes.Select(p => p.Id));
        Assert.All(second.Passes, p => Assert.False(p.CanRevoke));
        Assert.True(head.Passes.Single(p => p.Id == f.ByCoachPending.Id).CanRevoke);
        Assert.True(club.Passes.Single(p => p.Id == f.ByCoachPending.Id).CanRevoke);

        var give = await Assert.ThrowsAsync<ForbiddenException>(() => f.Create(f.AssistantUser, f.Played, sheet: true));
        var revoke = await Assert.ThrowsAsync<ForbiddenException>(() => f.Revoke(f.AssistantUser, f.ByCoachPending.Id));
        var search = await Assert.ThrowsAsync<ForbiddenException>(() => f.Search(f.AssistantUser, "titan"));
        Assert.Equal([ErrorCode.SquadHeadCoachOnly, ErrorCode.SquadHeadCoachOnly, ErrorCode.SquadHeadCoachOnly], [give.Code, revoke.Code, search.Code]);
        Assert.Empty(f.Added);
        Assert.Equal(MatchPassStatus.Pending, f.ByCoachPending.StatusOn(Now));
    }

    [Fact]
    public async Task The_rest_of_the_staff_still_sees_the_passes_they_gave_but_can_neither_revoke_them_nor_give_more()
    {
        var f = new MyPassesFixture();

        var given = await f.Handle<ListGivenPassesHandler, ListGivenPassesQuery, GivenPassesDto>(f.AssistantUser, new());
        var giveable = await f.Handle<ListGiveableMatchesHandler, ListGiveableMatchesQuery, IReadOnlyList<GiveableSquadDto>>(f.AssistantUser, new());

        Assert.False(given.CanGive);
        var pass = Assert.Single(given.Passes);
        Assert.Equal(f.ByOtherCoach.Id, pass.Pass.Id);
        Assert.Equal(MatchPassStatus.Pending, pass.Pass.Status);
        Assert.False(pass.Pass.CanRevoke);
        Assert.Empty(giveable);
    }

    [Fact]
    public async Task Without_a_current_head_coach_only_the_club_gives_passes()
    {
        var f = new MyPassesFixture();
        f.Squad.RemoveStaff(f.CoachId, Now.AddDays(-1));

        var second = await Assert.ThrowsAsync<ForbiddenException>(() => f.Create(f.AssistantUser, f.Played, sheet: true));
        Assert.Equal(ErrorCode.SquadHeadCoachOnly, second.Code);
        Assert.False((await f.List(f.AssistantUser)).CanGive);

        var byClub = await f.Create(f.ClubUser, f.Played, sheet: true);
        Assert.Equal(MatchPassStatus.Pending, byClub.Status);
    }
}
