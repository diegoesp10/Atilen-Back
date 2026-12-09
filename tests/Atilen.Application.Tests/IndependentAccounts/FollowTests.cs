using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Common;
using Atilen.Application.Personal;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Competitions;
using Atilen.Domain.Follows;
using Atilen.Domain.Matches;
using Atilen.Domain.OfficialSheets;
using Atilen.Domain.Players;
using Atilen.Domain.Standings;
using Atilen.Domain.Teams;

namespace Atilen.Application.Tests.IndependentAccounts;

// Seguir jugadores: el límite, los retirados por el club, los seguimientos de cada cuenta y quién puede seguir.
public class FollowTests : IndependentAccountTestBase
{
    private readonly Team _team = Team.Create("Real Avilés B", "AVI", null);
    private readonly FollowStoreFake _follows = new();

    [Fact]
    public async Task Following_twice_keeps_one_and_past_the_limit_it_is_a_conflict()
    {
        var coach = new Account(CoachId: Guid.NewGuid());
        var handler = FollowWith(coach, Teams());

        var first = await handler.Handle(new(FollowKind.Team, _team.Id, null, " Presiona alto "), default);
        var again = await handler.Handle(new(FollowKind.Team, _team.Id, null, null), default);

        Assert.Equal(first.Id, again.Id);
        Assert.Equal("Presiona alto", again.Note);
        Assert.Equal("Real Avilés B", again.Team.Name);
        Assert.Single(_follows.Items);

        var owner = FollowOwner.ForCoach(coach.CoachId!.Value);
        while (_follows.Items.Count < Follow.MaxPerAccount)
            _follows.Add(Follow.Team(owner, Guid.NewGuid(), null, Now));

        var error = await Assert.ThrowsAsync<ConflictException>(() => handler.Handle(new(FollowKind.Team, Guid.NewGuid(), null, null), default));
        Assert.Equal(ErrorCode.FollowLimit, error.Code);
    }

    [Fact]
    public async Task A_player_withdrawn_by_the_club_stops_showing_and_cannot_be_followed()
    {
        var entry = RosterEntry.Create(_team.Id, Guid.NewGuid(), "Pelayo Fernández", Position.Forward, null, Now);
        var coach = new Account(CoachId: Guid.NewGuid());
        var teams = Teams(entry);

        var followed = await FollowWith(coach, teams).Handle(new(FollowKind.Player, null, entry.Id, null), default);
        Assert.Equal("Pelayo Fernández", followed.Player!.FullName);
        Assert.False(followed.Withdrawn);

        entry.Hide();

        var card = Assert.Single(await new ListFollowsHandler(coach, Licensed(), _follows, Cards(teams)).Handle(new(), default));
        Assert.True(card.Withdrawn);
        Assert.Null(card.Player);

        var error = await Assert.ThrowsAsync<NotFoundException>(() =>
            FollowWith(new Account(PlayerId: Guid.NewGuid()), teams).Handle(new(FollowKind.Player, null, entry.Id, null), default));
        Assert.Equal(ErrorCode.RosterEntryNotFound, error.Code);
    }

    [Fact]
    public async Task Nobody_sees_or_touches_the_follows_of_another_account()
    {
        var mine = new Account(CoachId: Guid.NewGuid());
        var other = new Account(PlayerId: Guid.NewGuid());
        var teams = Teams();
        var followed = await FollowWith(mine, teams).Handle(new(FollowKind.Team, _team.Id, null, "Solo mía"), default);

        Assert.Empty(await new ListFollowsHandler(other, Licensed(), _follows, Cards(teams)).Handle(new(), default));
        var note = await Assert.ThrowsAsync<NotFoundException>(() =>
            new UpdateFollowNoteHandler(other, Licensed(), _follows, Cards(teams), Unit(), TimeProvider.System).Handle(new(followed.Id, "Mía"), default));
        Assert.Equal(ErrorCode.FollowNotFound, note.Code);
        await Assert.ThrowsAsync<NotFoundException>(() => new UnfollowHandler(other, Licensed(), _follows, Unit()).Handle(new(followed.Id), default));

        Assert.Equal("Solo mía", Assert.Single(_follows.Items).Note);
    }

    [Fact]
    public async Task A_club_cannot_follow_and_without_license_following_is_closed()
    {
        var club = await Assert.ThrowsAsync<ForbiddenException>(() =>
            new ListFollowsHandler(new Account(ClubId: Guid.NewGuid()), Licensed(), _follows, Cards(Teams())).Handle(new(), default));
        Assert.Equal(ErrorCode.FollowAccountOnly, club.Code);

        var coach = new Account(CoachId: Guid.NewGuid());
        var closed = await Assert.ThrowsAsync<ForbiddenException>(() =>
            new ListFollowsHandler(coach, Licensed(false), _follows, Cards(Teams())).Handle(new(), default));
        Assert.Equal(ErrorCode.LicenseAccountRequired, closed.Code);

        // Los botones «Seguir» preguntan sin error: sin licencia, o siendo un club, la respuesta es que no.
        Assert.False((await new GetFollowTargetsHandler(coach, Licensed(false), _follows).Handle(new(), default)).CanFollow);
        Assert.False((await new GetFollowTargetsHandler(new Account(ClubId: Guid.NewGuid()), Licensed(), _follows).Handle(new(), default)).CanFollow);
        Assert.True((await new GetFollowTargetsHandler(coach, Licensed(), _follows).Handle(new(), default)).CanFollow);
    }

    // El equipo existe sea cual sea su id: lo que se prueba es el seguimiento, no la búsqueda del equipo.
    private ITeamStore Teams(params RosterEntry[] entries) => Fake<ITeamStore>(
        (nameof(ITeamStore.GetByIdAsync), _ => Task.FromResult<Team?>(_team)),
        (nameof(ITeamStore.GetByIdsAsync), _ => Task.FromResult<IReadOnlyList<Team>>([_team])),
        (nameof(ITeamStore.GetRosterEntryAsync), args => Task.FromResult(entries.FirstOrDefault(e => e.Id == (Guid)args[0]!))),
        (nameof(ITeamStore.GetRosterEntriesAsync), _ => Task.FromResult<IReadOnlyList<RosterEntry>>(entries)),
        (nameof(ITeamStore.GetRosterAsync), _ => Task.FromResult<IReadOnlyList<RosterEntry>>(entries.Where(e => !e.Hidden).ToList())));

    private static FollowCards Cards(ITeamStore teams) => new(
        teams, Fake<ICompetitionStore>(), Fake<IStandingStore>(), Fake<IMatchStore>(), Fake<IOfficialSheetStore>(),
        Fake<Atilen.Application.Seasons.ISeasonContext>(), new PublicDataCache(TimeProvider.System), TimeProvider.System);

    private FollowHandler FollowWith(ICurrentUser user, ITeamStore teams) =>
        new(user, Licensed(), _follows, teams, Cards(teams), Unit(), TimeProvider.System);
}
