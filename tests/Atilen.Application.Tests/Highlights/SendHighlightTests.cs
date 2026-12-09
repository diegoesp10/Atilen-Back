using Atilen.Application.Common;
using Atilen.Domain.Alerts;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Highlights;

namespace Atilen.Application.Tests.Highlights;

// Mandar una jugada a los jugadores: quién la manda, a quién le llega y cuándo no se manda.
public class SendHighlightTests
{
    [Fact]
    public async Task The_coach_sends_a_play_to_the_players_with_an_account_and_each_gets_a_copy()
    {
        var f = new HighlightFixture();
        var card = await f.Create(f.CoachUser, players: [f.Pelayo.Id]);

        var result = await f.Send(f.CoachUser).Handle(new(card.Id, [f.Pelayo.Id, f.Xuan.Id, f.Iyan.Id]), default);

        Assert.Equal(["Iyán Suárez", "Pelayo Fernández"], result.Sent);
        Assert.Equal(["Xuan Sin Cuenta"], result.Skipped);
        var copy = f.Highlights.Items.Single(h => h.OwnerPlayerId == f.PelayoAccount.Id);
        Assert.Equal((HighlightOrigin.Sent, "Abel Pablo", card.Title), (copy.Origin, copy.SentByName, copy.Title));
        Assert.Equal([f.Pelayo.Id], copy.Players.Select(p => p.SquadPlayerId));
        Assert.Single(f.Clips.Items);
        Assert.Equal(2, f.Alerts.Count(a => a.Kind == AlertKind.HighlightReceived && a.Link == "/mis-jugadas"));

        var again = await Assert.ThrowsAsync<ConflictException>(() => f.Send(f.CoachUser).Handle(new(card.Id, [f.Pelayo.Id, f.Xuan.Id]), default));
        Assert.Equal(ErrorCode.HighlightNoRecipients, again.Code);
    }

    [Fact]
    public async Task Saving_and_sending_at_once_reaches_the_protagonists()
    {
        var f = new HighlightFixture();

        await f.Create(f.CoachUser, players: [f.Pelayo.Id, f.Xuan.Id], send: true);

        Assert.Equal(2, f.Highlights.Items.Count);
        Assert.Contains(f.Highlights.Items, h => h.OwnerPlayerId == f.PelayoAccount.Id && h.Origin == HighlightOrigin.Sent);
    }

    [Fact]
    public async Task Only_the_coach_sends_and_only_his_own_plays()
    {
        var f = new HighlightFixture();
        var mine = await f.Create(f.PelayoUser);
        var coachs = await f.Create(f.CoachUser, start: 100, end: 110);

        var player = await Assert.ThrowsAsync<ForbiddenException>(() => f.Send(f.PelayoUser).Handle(new(mine.Id, [f.Iyan.Id]), default));
        var other = await Assert.ThrowsAsync<NotFoundException>(() => f.Send(f.AssistantUser).Handle(new(coachs.Id, [f.Iyan.Id]), default));

        Assert.Equal(ErrorCode.HighlightSendNotAllowed, player.Code);
        Assert.Equal(ErrorCode.HighlightNotFound, other.Code);
    }

    [Fact]
    public async Task The_coach_sends_only_to_whoever_has_room()
    {
        var f = new HighlightFixture(perPlayer: 1);
        await f.Create(f.PelayoUser, start: 100, end: 110);
        var card = await f.Create(f.CoachUser);

        var recipients = await f.Recipients(f.CoachUser).Handle(new(card.Id), default);
        var result = await f.Send(f.CoachUser).Handle(new(card.Id, [f.Pelayo.Id, f.Iyan.Id]), default);

        Assert.False(recipients.Players.Single(p => p.SquadPlayerId == f.Pelayo.Id).HasRoom);
        Assert.True(recipients.Players.Single(p => p.SquadPlayerId == f.Iyan.Id).HasRoom);
        Assert.Equal(["Iyán Suárez"], result.Sent);
        Assert.Equal(["Pelayo Fernández"], result.Skipped);
        Assert.Equal(f.Club.Id, f.Highlights.Items.Single(h => h.OwnerPlayerId == f.IyanAccount.Id).CoveredByClubId);
    }

    [Fact]
    public async Task A_play_that_could_not_be_cut_is_not_sent()
    {
        var f = new HighlightFixture();
        var card = await f.Create(f.CoachUser);
        var clip = f.Clips.Items.Single();
        clip.StartRendering(f.Clock.GetUtcNow());
        clip.Fail("ffmpeg salió con 1", 1, f.Clock.GetUtcNow());

        var error = await Assert.ThrowsAsync<ConflictException>(() => f.Send(f.CoachUser).Handle(new(card.Id, [f.Iyan.Id]), default));

        Assert.Equal(ErrorCode.HighlightNotSendable, error.Code);
    }
}
