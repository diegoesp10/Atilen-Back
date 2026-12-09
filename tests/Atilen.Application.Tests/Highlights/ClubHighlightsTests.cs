using Atilen.Application.Common;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Highlights;
using Atilen.Domain.Licensing;

namespace Atilen.Application.Tests.Highlights;

// Lo que ve el club: las jugadas de sus jugadores y su espacio de vídeo (cada recorte que ocupa, de quién es y verlo).
public class ClubHighlightsTests
{
    [Fact]
    public async Task The_club_sees_the_plays_of_its_players_and_who_already_left()
    {
        var f = new HighlightFixture();
        var pelayos = await f.Create(f.PelayoUser);
        var coachs = await f.Create(f.CoachUser, start: 100, end: 110);
        foreach (var clip in f.Clips.Items) f.Render(clip, $"clubs/cd-vallobin/jugadas/{clip.Id:N}.mp4");

        var before = await f.ClubView().Handle(new(), default);
        var team = Assert.Single(before.Teams);
        Assert.Equal((10, 1), (before.PerPlayer, before.Covered));
        Assert.Equal(["Pelayo Fernández", "Iyán Suárez"], team.Players.Select(p => p.Name));
        Assert.Equal(pelayos.Id, Assert.Single(team.Players[0].Highlights).Id);
        Assert.Empty(before.Former);

        // Las ve como su dueño; las del cuerpo técnico no son de esta página.
        Assert.NotNull(await f.IssueTicket(f.ClubUser).Handle(new(pelayos.Id), default));
        await Assert.ThrowsAsync<NotFoundException>(() => f.IssueTicket(f.ClubUser).Handle(new(coachs.Id), default));

        f.Squad.RemovePlayer(f.Pelayo.Id, f.Clock.GetUtcNow());
        await f.Release().ReleaseAsync(f.Squad, f.PelayoAccount.Id, f.Clock.GetUtcNow(), default);
        var after = await f.ClubView().Handle(new(), default);

        Assert.Equal(["Iyán Suárez"], Assert.Single(after.Teams).Players.Select(p => p.Name));
        var former = Assert.Single(after.Former);
        Assert.Equal(("Pelayo Fernández", false, 0, 1), (former.Name, former.InClub, former.Covered, former.Highlights.Count));
    }

    [Fact]
    public async Task The_club_storage_lists_each_clip_that_takes_space_with_who_keeps_it()
    {
        var f = new HighlightFixture { Stored = StorageUnits.Gb(10) };
        var play = await f.Create(f.CoachUser);
        await f.Send(f.CoachUser).Handle(new(play.Id, [f.Pelayo.Id, f.Iyan.Id]), default);
        f.Render(f.Clips.Items.Single(), "clubs/cd-vallobin/jugadas/golazo.mp4", sizeBytes: StorageUnits.Gb(1));
        await f.RateWithClips(f.ClubUser, f.Clip(100, 112));
        f.Render(f.Clips.Items.Single(c => c.StartSeconds == 100), "clubs/cd-vallobin/jugadas/penalti.mp4");
        // Lo que aún se está recortando no ocupa todavía.
        await f.Create(f.PelayoUser, start: 200, end: 210);

        var report = await f.StorageReport().Handle(new(), default);

        var team = Assert.Single(report.Teams);
        Assert.Equal((2, StorageUnits.Gb(1) + 4_000_000), (report.Highlights, report.HighlightBytes));
        Assert.Equal((2, StorageUnits.Gb(1) + 4_000_000), (team.Highlights, team.HighlightBytes));
        Assert.Equal(StorageUnits.Gb(1) + 4_000_000 + HighlightFixture.VideoBytes, report.Summary.UsedBytes);
        Assert.Collection(report.Clips,
            golazo =>
            {
                Assert.Equal(("Golazo de Pelayo", HighlightKind.Goal, "CD Vallobín vs Real Titánico"), (golazo.Title, golazo.Kind, golazo.MatchTitle));
                Assert.Equal((1, 2, 0, StorageUnits.Gb(1), false), (golazo.StaffCopies, golazo.PlayerCopies, golazo.RefereeNotes, golazo.SizeBytes, golazo.VideoDeleted));
                Assert.Equal(f.Played.KickoffAt, golazo.KickoffAt);
            },
            penalti =>
            {
                Assert.Null(penalti.Title);
                Assert.Null(penalti.Kind);
                Assert.Equal((0, 0, 1, 12m), (penalti.StaffCopies, penalti.PlayerCopies, penalti.RefereeNotes, penalti.DurationSeconds));
            });

        // Borrado el vídeo del partido, las jugadas siguen y siguen ocupando.
        f.Video.Delete(f.Clock.GetUtcNow());
        var after = await f.StorageReport().Handle(new(), default);
        Assert.Empty(after.Videos);
        Assert.All(after.Clips, c => Assert.True(c.VideoDeleted));
        Assert.Equal(StorageUnits.Gb(1) + 4_000_000, after.Summary.UsedBytes);
    }

    [Fact]
    public async Task The_club_watches_any_clip_of_its_teams_and_nobody_else_does()
    {
        var f = new HighlightFixture();
        await f.Create(f.CoachUser);
        var clip = f.Clips.Items.Single();

        var notYet = await Assert.ThrowsAsync<ConflictException>(() => f.IssueClubClipTicket(f.ClubUser).Handle(new(clip.Id), default));
        Assert.Equal(ErrorCode.HighlightNotReady, notYet.Code);

        // Las del cuerpo técnico también: ocupan su espacio.
        f.Render(clip, "clubs/cd-vallobin/jugadas/golazo.mp4");
        f.Clips.AddPoster(HighlightPoster.For(clip.Id, [0xFF, 0xD8, 0xFF, 0xD9]));
        var ticket = await f.IssueClubClipTicket(f.ClubUser).Handle(new(clip.Id), default);
        var stream = await f.OpenClubClip().Handle(new(clip.Id, ticket.Ticket), default);
        Assert.Equal(new Uri("https://r2.example/clubs/cd-vallobin/jugadas/golazo.mp4"), stream.Redirect);
        Assert.NotEmpty((await f.ClubClipPoster(f.ClubUser).Handle(new(clip.Id), default)).Content);

        // Solo la cuenta de su club, y el ticket solo vale para ese recorte y para verlo.
        await Assert.ThrowsAsync<ForbiddenException>(() => f.IssueClubClipTicket(f.CoachUser).Handle(new(clip.Id), default));
        var rival = Club.Register(Guid.NewGuid(), "Real Titánico", f.Clock.GetUtcNow());
        rival.AddTeam(f.Rival.Id, f.Clock.GetUtcNow());
        f.OtherClubs.Add(rival);
        var rivalUser = new User(rival.UserId, ClubId: rival.Id);
        await Assert.ThrowsAsync<NotFoundException>(() => f.IssueClubClipTicket(rivalUser).Handle(new(clip.Id), default));
        await Assert.ThrowsAsync<NotFoundException>(() => f.ClubClipPoster(rivalUser).Handle(new(clip.Id), default));
        await Assert.ThrowsAsync<ForbiddenException>(() => f.OpenClubClip().Handle(new(Guid.NewGuid(), ticket.Ticket), default));
        var download = f.Tickets.Issue(clip.Id, f.Club.UserId, download: true).Ticket;
        await Assert.ThrowsAsync<ForbiddenException>(() => f.OpenClubClip().Handle(new(clip.Id, download), default));
    }
}
