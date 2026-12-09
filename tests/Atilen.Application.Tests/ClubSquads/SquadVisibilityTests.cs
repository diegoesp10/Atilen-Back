using Atilen.Application.Common;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Squads;
using static Atilen.Application.Tests.ClubSquads.ClubSquadFixture;

namespace Atilen.Application.Tests.ClubSquads;

// La visibilidad de la plantilla hacia fuera: la deciden el primer entrenador y el club.
public class SquadVisibilityTests
{
    // Abrir la plantilla hacia fuera (la visibilidad y los pases) es del primer entrenador y del club; el resto del cuerpo
    // técnico la lleva igual, pero no decide quién más la ve.
    [Fact]
    public async Task The_squad_says_that_only_the_head_coach_and_the_club_open_it_to_outsiders()
    {
        var f = new ClubSquadFixture();
        var assistant = f.AddStaff(StaffRole.AssistantCoach);

        var club = await f.GetSquad(f.ClubUser).Handle(new(f.Squad.Id), default);
        var head = await f.GetSquad(f.CoachUser).Handle(new(f.Squad.Id), default);
        var second = await f.GetSquad(assistant).Handle(new(f.Squad.Id), default);

        Assert.Equal((true, true, false), (club.CanGrantAccess, head.CanGrantAccess, second.CanGrantAccess));
        Assert.Equal((true, true), (second.CanManage, second.CanSupervise));
    }

    [Theory]
    [InlineData(StaffRole.AssistantCoach)]
    [InlineData(StaffRole.Delegate)]
    [InlineData(StaffRole.Physio)]
    [InlineData(StaffRole.Analyst)]
    [InlineData(StaffRole.Other)]
    public async Task The_rest_of_the_staff_cannot_change_the_visibility_of_the_squad(StaffRole role)
    {
        var f = new ClubSquadFixture();
        var member = f.AddStaff(role);

        var error = await Assert.ThrowsAsync<ForbiddenException>(() =>
            f.SetVisibility(member).Handle(new(f.Squad.Id, SquadVisibility.Public), default));

        Assert.Equal(ErrorCode.SquadHeadCoachOnly, error.Code);
        Assert.Equal(SquadVisibility.Private, f.Squad.Visibility);
        Assert.Equal(0, f.Saves);
    }

    [Fact]
    public async Task The_head_coach_and_the_club_change_the_visibility_of_the_squad()
    {
        var f = new ClubSquadFixture();

        var opened = await f.SetVisibility(f.CoachUser).Handle(new(f.Squad.Id, SquadVisibility.Public), default);
        Assert.Equal(SquadVisibility.Public, f.Squad.Visibility);
        Assert.True(opened.CanGrantAccess);

        await f.SetVisibility(f.ClubUser).Handle(new(f.Squad.Id, SquadVisibility.Private), default);
        Assert.Equal(SquadVisibility.Private, f.Squad.Visibility);
        Assert.Equal(2, f.Saves);
    }

    [Fact]
    public async Task Without_a_current_head_coach_only_the_club_changes_the_visibility()
    {
        var f = new ClubSquadFixture();
        var assistant = f.AddStaff(StaffRole.AssistantCoach);
        f.Squad.RemoveStaff(f.Coach.Id, Now);

        var former = await Assert.ThrowsAsync<ForbiddenException>(() =>
            f.SetVisibility(f.CoachUser).Handle(new(f.Squad.Id, SquadVisibility.Public), default));
        var second = await Assert.ThrowsAsync<ForbiddenException>(() =>
            f.SetVisibility(assistant).Handle(new(f.Squad.Id, SquadVisibility.Public), default));
        Assert.Equal(ErrorCode.SquadManagersOnly, former.Code);
        Assert.Equal(ErrorCode.SquadHeadCoachOnly, second.Code);

        await f.SetVisibility(f.ClubUser).Handle(new(f.Squad.Id, SquadVisibility.Public), default);
        Assert.Equal(SquadVisibility.Public, f.Squad.Visibility);
    }

    [Fact]
    public async Task Another_club_cannot_change_the_visibility_of_the_squad()
    {
        var f = new ClubSquadFixture();
        var other = Club.Register(Guid.NewGuid(), "Real Titánico", Now);
        other.AddTeam(f.Rival.Id, Now);
        f.OtherClubs.Add(other);

        var error = await Assert.ThrowsAsync<ForbiddenException>(() =>
            f.SetVisibility(new User(ClubId: other.Id, UserId: other.UserId)).Handle(new(f.Squad.Id, SquadVisibility.Public), default));

        Assert.Equal(ErrorCode.SquadManagersOnly, error.Code);
        Assert.Equal(SquadVisibility.Private, f.Squad.Visibility);
    }
}
