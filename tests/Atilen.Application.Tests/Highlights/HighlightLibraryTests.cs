using Atilen.Application.Common;
using Atilen.Application.Highlights;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Players;

namespace Atilen.Application.Tests.Highlights;

// La biblioteca de jugadas de cada cuenta: verlas, listarlas y borrarlas.
public class HighlightLibraryTests
{
    [Fact]
    public async Task Deleting_keeps_the_copies_of_others_and_the_clip_goes_with_the_last_one()
    {
        var f = new HighlightFixture();
        var coachs = await f.Create(f.CoachUser, players: [f.Pelayo.Id], send: true);
        var clip = f.Clips.Items.Single();
        f.Render(clip, "clubs/cd-vallobin/jugadas/golazo.mp4");

        await f.Delete(f.CoachUser).Handle(new(coachs.Id), default);
        Assert.Single(f.Clips.Items);
        Assert.Empty(f.DeletedFiles);

        var pelayos = f.Highlights.Items.Single();
        await f.Delete(f.PelayoUser).Handle(new(pelayos.Id), default);
        Assert.Empty(f.Clips.Items);
        Assert.Equal(["clubs/cd-vallobin/jugadas/golazo.mp4"], f.DeletedFiles);
    }

    [Fact]
    public async Task A_play_is_watched_by_its_owner_once_it_is_cut()
    {
        var f = new HighlightFixture();
        var card = await f.Create(f.CoachUser);

        var notYet = await Assert.ThrowsAsync<ConflictException>(() => f.IssueTicket(f.CoachUser).Handle(new(card.Id), default));
        Assert.Equal(ErrorCode.HighlightNotReady, notYet.Code);

        f.Render(f.Clips.Items.Single(), "clubs/cd-vallobin/jugadas/golazo.mp4");
        var ticket = await f.IssueTicket(f.CoachUser).Handle(new(card.Id), default);
        var stream = await f.OpenStream().Handle(new(card.Id, ticket.Ticket), default);
        Assert.Equal(new Uri("https://r2.example/clubs/cd-vallobin/jugadas/golazo.mp4"), stream.Redirect);

        await Assert.ThrowsAsync<NotFoundException>(() => f.IssueTicket(f.PelayoUser).Handle(new(card.Id), default));
        var someoneElse = f.Tickets.Issue(card.Id, f.PelayoAccount.UserId).Ticket;
        await Assert.ThrowsAsync<NotFoundException>(() => f.OpenStream().Handle(new(card.Id, someoneElse), default));
    }

    [Fact]
    public async Task Each_account_lists_only_its_own_plays_and_they_survive_the_video()
    {
        var f = new HighlightFixture();
        await f.Create(f.CoachUser);
        await f.Create(f.PelayoUser, start: 100, end: 110);
        f.Video.Delete(f.Clock.GetUtcNow());

        var coachs = await f.List(f.CoachUser).Handle(new(), default);
        var pelayos = await f.List(f.PelayoUser).Handle(new(), default);

        Assert.Equal(754.3m, Assert.Single(coachs).StartSeconds);
        Assert.Equal(100m, Assert.Single(pelayos).StartSeconds);
    }

    [Fact]
    public async Task Without_plays_every_library_is_empty_and_still_says_how_many_fit()
    {
        var f = new HighlightFixture();
        var loose = Player.Register(Guid.NewGuid(), "Xuan Sin Club", Position.Defender, null, f.Clock.GetUtcNow());
        var looseUser = new User(loose.UserId, PlayerId: loose.Id);

        Assert.Empty(await f.List(f.CoachUser).Handle(new(), default));
        Assert.Empty(await f.List(f.PelayoUser).Handle(new(), default));
        Assert.Empty(await f.List(looseUser).Handle(new(), default));

        // Al cuerpo técnico se las cubre el club de cada vídeo; al jugador, el de su plantilla; sin club ni licencia, ninguna.
        Assert.Equal(new HighlightQuotaDto(0, 200, null, null, 0, false, true), await f.Quota(f.CoachUser));
        Assert.Equal(new HighlightQuotaDto(0, 200, "CD Vallobín", 10, 0, false, true), await f.Quota(f.PelayoUser));
        Assert.Equal(new HighlightQuotaDto(0, 200, null, null, 0, false, false), await f.Quota(looseUser));

        var club = await f.ClubView().Handle(new(), default);
        Assert.Equal(0, club.Covered);
        Assert.All(Assert.Single(club.Teams).Players, p => Assert.Empty(p.Highlights));
        Assert.Empty(club.Former);
    }
}
