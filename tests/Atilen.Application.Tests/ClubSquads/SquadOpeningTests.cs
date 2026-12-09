using Atilen.Application.Common;
using Atilen.Domain.Common.Errors;

namespace Atilen.Application.Tests.ClubSquads;

// El club abre la plantilla de su equipo: sin técnicos, con la plantilla publicada y nunca la de un equipo ajeno.
public class SquadOpeningTests
{
    [Fact]
    public async Task The_club_opens_the_squad_of_its_team_without_coaches_and_with_the_published_roster()
    {
        var f = new ClubSquadFixture(withSquad: false);

        var first = await f.Open().Handle(new(f.Team.Id, f.Played.Id), default);
        var again = await f.Open().Handle(new(f.Team.Id, null), default);

        var squad = Assert.Single(f.Squads);
        Assert.Equal(squad.Id, first.SquadId);
        Assert.Equal(first.SquadId, again.SquadId);
        Assert.Empty(squad.Staff);
        Assert.Equal(["Pelayo Fernández"], squad.ActivePlayers.Select(p => p.FullName));
    }

    [Fact]
    public async Task A_player_published_twice_by_the_provider_enters_the_squad_once()
    {
        var f = new ClubSquadFixture(withSquad: false, publishedTwice: true);

        await f.Open().Handle(new(f.Team.Id, null), default);

        Assert.Equal(["Pelayo Fernández"], f.Squad.ActivePlayers.Select(p => p.FullName));
    }

    [Fact]
    public async Task A_club_cannot_open_the_squad_of_a_team_it_does_not_manage()
    {
        var f = new ClubSquadFixture(withSquad: false);

        var error = await Assert.ThrowsAsync<ForbiddenException>(() => f.Open().Handle(new(f.Rival.Id, null), default));

        Assert.Equal(ErrorCode.ClubTeamNotLinked, error.Code);
        Assert.Empty(f.Squads);
    }
}
