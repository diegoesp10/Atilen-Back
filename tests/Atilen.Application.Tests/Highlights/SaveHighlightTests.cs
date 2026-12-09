using Atilen.Application.Common;
using Atilen.Domain.Alerts;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Highlights;
using Atilen.Domain.Licensing;

namespace Atilen.Application.Tests.Highlights;

// Guardar jugadas: quién puede, sus protagonistas, el tramo que se recorta una vez y lo que cabe en la biblioteca y
// en el espacio del club.
public class SaveHighlightTests
{
    [Fact]
    public async Task The_coach_saves_a_play_with_its_protagonists_and_it_waits_to_be_cut()
    {
        var f = new HighlightFixture();

        var card = await f.Create(f.CoachUser, players: [f.Pelayo.Id]);

        var clip = Assert.Single(f.Clips.Items);
        Assert.Equal((HighlightClipStatus.Pending, f.Video.Id, f.Team.Id), (clip.Status, clip.VideoId, clip.TeamId));
        Assert.Equal((754.3m, 769.0m), (card.StartSeconds, card.EndSeconds));
        Assert.Equal("CD Vallobín vs Real Titánico", card.MatchTitle);
        Assert.Equal("Pelayo Fernández", Assert.Single(card.Players).Name);
        Assert.True(card.CanSend);
        Assert.False(card.HasPoster);
        Assert.Equal(1, f.Wakes);
    }

    [Fact]
    public async Task The_player_is_always_the_protagonist_of_his_own_plays()
    {
        var f = new HighlightFixture();

        var card = await f.Create(f.PelayoUser, players: [f.Iyan.Id]);

        Assert.Equal(f.Pelayo.Id, Assert.Single(card.Players).SquadPlayerId);
        Assert.False(card.CanSend);
        Assert.Equal(f.PelayoAccount.Id, Assert.Single(f.Highlights.Items).OwnerPlayerId);
    }

    [Fact]
    public async Task The_club_and_whoever_is_not_in_the_squad_cannot_save_plays()
    {
        var f = new HighlightFixture();
        var outsider = Coach.Register(Guid.NewGuid(), "Técnico de fuera", f.Clock.GetUtcNow());

        var club = await Assert.ThrowsAsync<ForbiddenException>(() => f.Create(new User(f.Club.UserId, ClubId: f.Club.Id)));
        var stranger = await Assert.ThrowsAsync<ForbiddenException>(() => f.Create(new User(outsider.UserId, CoachId: outsider.Id)));

        Assert.Equal(ErrorCode.HighlightOwnerInvalid, club.Code);
        Assert.Equal(ErrorCode.HighlightNotAllowed, stranger.Code);
        Assert.Empty(f.Clips.Items);
    }

    [Fact]
    public async Task The_same_stretch_is_cut_once_and_nobody_saves_it_twice()
    {
        var f = new HighlightFixture();

        await f.Create(f.CoachUser);
        await f.Create(f.PelayoUser);
        var twice = await Assert.ThrowsAsync<ConflictException>(() => f.Create(f.CoachUser));

        Assert.Single(f.Clips.Items);
        Assert.Equal(2, f.Highlights.Items.Count);
        Assert.Equal(ErrorCode.HighlightAlreadySaved, twice.Code);
    }

    [Fact]
    public async Task Protagonists_are_active_players_of_the_squad()
    {
        var f = new HighlightFixture();
        f.Squad.RemovePlayer(f.Iyan.Id, f.Clock.GetUtcNow());

        var error = await Assert.ThrowsAsync<DomainException>(() => f.Create(f.CoachUser, players: [f.Iyan.Id]));

        Assert.Equal(ErrorCode.HighlightPlayerNotInSquad, error.Code);
    }

    [Fact]
    public async Task A_full_library_saves_no_more()
    {
        var f = new HighlightFixture(perPlayer: 1, perAccount: 1);
        await f.Create(f.CoachUser);

        var error = await Assert.ThrowsAsync<ConflictException>(() => f.Create(f.CoachUser, start: 100, end: 110));

        Assert.Equal(ErrorCode.HighlightLimitReached, error.Code);
    }

    [Fact]
    public async Task A_new_clip_has_to_fit_in_the_club_space()
    {
        var f = new HighlightFixture { Stored = StorageUnits.Gb(50) };

        var error = await Assert.ThrowsAsync<ConflictException>(() => f.Create(f.CoachUser));

        Assert.Equal(ErrorCode.VideoClubStorageFull, error.Code);
        Assert.Empty(f.Clips.Items);
        Assert.Contains(f.Alerts, a => a.Kind == AlertKind.VideoStorageLow);
    }
}
