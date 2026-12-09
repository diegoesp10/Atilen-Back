using System.Reflection;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Videos;
using Atilen.Application.Common;
using Atilen.Application.Highlights;
using Atilen.Application.Licensing;
using Atilen.Application.Referees;
using Atilen.Application.Videos;
using Atilen.Domain.Alerts;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Competitions;
using Atilen.Domain.Highlights;
using Atilen.Domain.Licensing;
using Atilen.Domain.Matches;
using Atilen.Domain.Players;
using Atilen.Domain.Referees;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using Atilen.Domain.Videos;
using Atilen.Infrastructure.Videos;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Atilen.Application.Tests;

// Jugadas destacadas (Diego, 06-12-2026): el cuerpo técnico y los jugadores de la plantilla guardan tramos del vídeo del
// partido en su biblioteca; el técnico se las manda a sus jugadores; cada tramo se recorta una vez y cuenta en el espacio
// del club; la jugada sigue aunque se borre el vídeo.
public class HighlightsTests
{
    [Fact]
    public async Task The_coach_saves_a_play_with_its_protagonists_and_it_waits_to_be_cut()
    {
        var f = new Fixture();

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
        var f = new Fixture();

        var card = await f.Create(f.PelayoUser, players: [f.Iyan.Id]);

        Assert.Equal(f.Pelayo.Id, Assert.Single(card.Players).SquadPlayerId);
        Assert.False(card.CanSend);
        Assert.Equal(f.PelayoAccount.Id, Assert.Single(f.Highlights.Items).OwnerPlayerId);
    }

    [Fact]
    public async Task The_club_and_whoever_is_not_in_the_squad_cannot_save_plays()
    {
        var f = new Fixture();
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
        var f = new Fixture();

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
        var f = new Fixture();
        f.Squad.RemovePlayer(f.Iyan.Id, f.Clock.GetUtcNow());

        var error = await Assert.ThrowsAsync<DomainException>(() => f.Create(f.CoachUser, players: [f.Iyan.Id]));

        Assert.Equal(ErrorCode.HighlightPlayerNotInSquad, error.Code);
    }

    [Fact]
    public async Task A_full_library_saves_no_more()
    {
        var f = new Fixture(perPlayer: 1, perAccount: 1);
        await f.Create(f.CoachUser);

        var error = await Assert.ThrowsAsync<ConflictException>(() => f.Create(f.CoachUser, start: 100, end: 110));

        Assert.Equal(ErrorCode.HighlightLimitReached, error.Code);
    }

    [Fact]
    public async Task A_new_clip_has_to_fit_in_the_club_space()
    {
        var f = new Fixture { Stored = StorageUnits.Gb(50) };

        var error = await Assert.ThrowsAsync<ConflictException>(() => f.Create(f.CoachUser));

        Assert.Equal(ErrorCode.VideoClubStorageFull, error.Code);
        Assert.Empty(f.Clips.Items);
        Assert.Contains(f.Alerts, a => a.Kind == AlertKind.VideoStorageLow);
    }

    [Fact]
    public async Task The_coach_sends_a_play_to_the_players_with_an_account_and_each_gets_a_copy()
    {
        var f = new Fixture();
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
        var f = new Fixture();

        await f.Create(f.CoachUser, players: [f.Pelayo.Id, f.Xuan.Id], send: true);

        Assert.Equal(2, f.Highlights.Items.Count);
        Assert.Contains(f.Highlights.Items, h => h.OwnerPlayerId == f.PelayoAccount.Id && h.Origin == HighlightOrigin.Sent);
    }

    [Fact]
    public async Task Only_the_coach_sends_and_only_his_own_plays()
    {
        var f = new Fixture();
        var mine = await f.Create(f.PelayoUser);
        var coachs = await f.Create(f.CoachUser, start: 100, end: 110);

        var player = await Assert.ThrowsAsync<ForbiddenException>(() => f.Send(f.PelayoUser).Handle(new(mine.Id, [f.Iyan.Id]), default));
        var other = await Assert.ThrowsAsync<NotFoundException>(() => f.Send(f.AssistantUser).Handle(new(coachs.Id, [f.Iyan.Id]), default));

        Assert.Equal(ErrorCode.HighlightSendNotAllowed, player.Code);
        Assert.Equal(ErrorCode.HighlightNotFound, other.Code);
    }

    [Fact]
    public async Task Deleting_keeps_the_copies_of_others_and_the_clip_goes_with_the_last_one()
    {
        var f = new Fixture();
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
        var f = new Fixture();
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
        var f = new Fixture();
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
        var f = new Fixture();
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

    [Fact]
    public async Task The_renderer_cuts_the_stretch_publishes_it_next_to_the_club_videos_and_keeps_the_poster()
    {
        var f = new Fixture();
        await f.Create(f.CoachUser);
        var renderer = f.Renderer();

        var clip = await renderer.ClaimNextAsync(default);
        await renderer.RenderAsync(clip!, default);

        Assert.True(clip!.IsReady);
        Assert.Equal((754.3, 14.7), (f.Clipper.LastStart, f.Clipper.LastSeconds));
        Assert.StartsWith("clubs/cd-vallobin/jugadas/", clip.StorageKey);
        Assert.Contains("-jugada-12m34s", clip.StorageKey);
        Assert.Equal(1080, clip.Height);
        Assert.NotNull(f.Clips.Posters.GetValueOrDefault(clip.Id));
    }

    [Fact]
    public async Task A_clip_whose_video_was_deleted_cannot_be_cut_and_a_failure_retries()
    {
        var f = new Fixture();
        await f.Create(f.CoachUser);
        await f.Create(f.CoachUser, start: 100, end: 110);
        var renderer = f.Renderer();

        f.Clipper.Fail = true;
        var failing = await renderer.ClaimNextAsync(default);
        await renderer.RenderAsync(failing!, default);
        Assert.Equal((HighlightClipStatus.Pending, "ffmpeg salió con 1"), (failing!.Status, failing.Error));
        Assert.Empty(f.Published);

        f.Video.Delete(f.Clock.GetUtcNow());
        var orphan = await renderer.ClaimNextAsync(default);
        await renderer.RenderAsync(orphan!, default);
        Assert.Equal(HighlightClipStatus.Failed, orphan!.Status);
    }

    [Fact]
    public async Task Clips_nobody_keeps_are_purged_after_a_while()
    {
        var f = new Fixture();
        await f.Create(f.CoachUser);
        f.Render(f.Clips.Items.Single(), "clubs/cd-vallobin/jugadas/golazo.mp4");
        f.Highlights.Items.Clear();

        Assert.Equal(0, await f.Renderer().PurgeUnusedAsync(default));
        f.Clock.Advance(TimeSpan.FromHours(25));
        Assert.Equal(1, await f.Renderer().PurgeUnusedAsync(default));

        Assert.Empty(f.Clips.Items);
        Assert.Equal(["clubs/cd-vallobin/jugadas/golazo.mp4"], f.DeletedFiles);
    }

    [Fact]
    public async Task The_club_space_counts_the_highlight_clips()
    {
        var f = new Fixture { Stored = StorageUnits.Gb(10) };
        await f.Create(f.CoachUser);
        f.Render(f.Clips.Items.Single(), "clubs/cd-vallobin/jugadas/golazo.mp4", sizeBytes: StorageUnits.Gb(1));

        var summary = await f.Space.DescribeAsync(f.Club, f.License, default);

        Assert.Equal(StorageUnits.Gb(11), summary.UsedBytes);
    }

    [Fact]
    public async Task The_club_covers_a_few_plays_per_player_and_his_own_license_the_rest()
    {
        var f = new Fixture(perPlayer: 2);
        await f.Create(f.PelayoUser, start: 100, end: 110);
        await f.Create(f.PelayoUser, start: 200, end: 210);

        var full = await Assert.ThrowsAsync<ConflictException>(() => f.Create(f.PelayoUser, start: 300, end: 310));
        Assert.Equal(ErrorCode.HighlightClubQuotaFull, full.Code);
        Assert.Equal(new HighlightQuotaDto(2, 200, "CD Vallobín", 2, 2, false, false), await f.Quota(f.PelayoUser));

        f.GiveOwnLicense(f.PelayoAccount);
        var own = await f.Create(f.PelayoUser, start: 300, end: 310);

        Assert.Null(own.CoveredBy);
        Assert.All(f.Highlights.Items.Where(h => h.Id != own.Id), h => Assert.Equal(f.Club.Id, h.CoveredByClubId));
        Assert.Equal(new HighlightQuotaDto(3, 200, "CD Vallobín", 2, 2, true, true), await f.Quota(f.PelayoUser));
    }

    [Fact]
    public async Task What_his_own_license_covers_does_not_take_club_space()
    {
        var f = new Fixture(perPlayer: 0) { Stored = StorageUnits.Gb(50) };
        f.GiveOwnLicense(f.PelayoAccount);

        await f.Create(f.PelayoUser);
        f.Render(f.Clips.Items.Single(), "clubs/cd-vallobin/jugadas/golazo.mp4", sizeBytes: StorageUnits.Gb(1));

        Assert.Equal(StorageUnits.Gb(50), (await f.Space.DescribeAsync(f.Club, f.License, default)).UsedBytes);

        // En cuanto lo guarda alguien a quien se lo cubre el club, el recorte cuenta y tiene que caber.
        var coach = await Assert.ThrowsAsync<ConflictException>(() => f.Create(f.CoachUser));
        Assert.Equal(ErrorCode.VideoClubStorageFull, coach.Code);
    }

    [Fact]
    public async Task The_coach_sends_only_to_whoever_has_room()
    {
        var f = new Fixture(perPlayer: 1);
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
        var f = new Fixture();
        var card = await f.Create(f.CoachUser);
        var clip = f.Clips.Items.Single();
        clip.StartRendering(f.Clock.GetUtcNow());
        clip.Fail("ffmpeg salió con 1", 1, f.Clock.GetUtcNow());

        var error = await Assert.ThrowsAsync<ConflictException>(() => f.Send(f.CoachUser).Handle(new(card.Id, [f.Iyan.Id]), default));

        Assert.Equal(ErrorCode.HighlightNotSendable, error.Code);
    }

    [Fact]
    public async Task When_the_player_leaves_the_club_his_plays_pass_to_his_account()
    {
        var f = new Fixture { Stored = StorageUnits.Gb(10) };
        await f.Create(f.PelayoUser);
        f.Render(f.Clips.Items.Single(), "clubs/cd-vallobin/jugadas/golazo.mp4", sizeBytes: StorageUnits.Gb(1));
        Assert.Equal(StorageUnits.Gb(11), (await f.Space.DescribeAsync(f.Club, f.License, default)).UsedBytes);

        f.Squad.RemovePlayer(f.Pelayo.Id, f.Clock.GetUtcNow());
        await f.Release().ReleaseAsync(f.Squad, f.PelayoAccount.Id, f.Clock.GetUtcNow(), default);

        var kept = Assert.Single(await f.List(f.PelayoUser).Handle(new(), default));
        Assert.Null(kept.CoveredBy);
        Assert.Equal(StorageUnits.Gb(10), (await f.Space.DescribeAsync(f.Club, f.License, default)).UsedBytes);
        var alert = Assert.Single(f.Alerts, a => a.Kind == AlertKind.HighlightCoverEnded);
        Assert.Equal((f.PelayoAccount.Id, "/mis-jugadas"), (alert.PlayerId!.Value, alert.Link));
    }

    [Fact]
    public async Task Moving_to_another_team_of_the_club_keeps_the_cover()
    {
        var f = new Fixture();
        await f.Create(f.PelayoUser);
        var filial = Team.Create("CD Vallobín B", "VAB", null);
        f.Club.AddTeam(filial.Id, f.Clock.GetUtcNow());
        var other = Squad.Create(filial.Id, f.Squad.SeasonId, f.Uploader.Id, f.Clock.GetUtcNow());
        other.LinkPlayer(other.AddPlayer("Pelayo Fernández", Position.Forward, null, null, f.Clock.GetUtcNow()).Id, f.PelayoAccount.Id);
        f.OtherSquads.Add(other);

        f.Squad.RemovePlayer(f.Pelayo.Id, f.Clock.GetUtcNow());
        await f.Release().ReleaseAsync(f.Squad, f.PelayoAccount.Id, f.Clock.GetUtcNow(), default);

        Assert.Equal(f.Club.Id, f.Highlights.Items.Single().CoveredByClubId);
        Assert.DoesNotContain(f.Alerts, a => a.Kind == AlertKind.HighlightCoverEnded);
    }

    [Fact]
    public async Task The_club_sees_the_plays_of_its_players_and_who_already_left()
    {
        var f = new Fixture();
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

    // --- El espacio de vídeo del club: cada recorte que ocupa, de quién es y verlo ---

    [Fact]
    public async Task The_club_storage_lists_each_clip_that_takes_space_with_who_keeps_it()
    {
        var f = new Fixture { Stored = StorageUnits.Gb(10) };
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
        Assert.Equal(StorageUnits.Gb(1) + 4_000_000 + Fixture.VideoBytes, report.Summary.UsedBytes);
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
        var f = new Fixture();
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

    // --- Jugadas adjuntas a las notas a los árbitros: el mismo recorte que las jugadas destacadas ---

    [Fact]
    public async Task A_rating_with_clips_cuts_them_from_the_team_video_and_shows_them_while_they_are_prepared()
    {
        var f = new Fixture();
        var rating = await f.RateWithClips(f.ClubUser, f.Clip(754.34m, 769m, RefereeCallVerdict.Wrong, RefereeCallKind.Penalty, 67, "Agarrón dentro del área"));

        var clip = Assert.Single(f.Clips.Items);
        Assert.Equal((f.Video.Id, 754.3m, 769m, HighlightClipStatus.Pending), (clip.VideoId, clip.StartSeconds, clip.EndSeconds, clip.Status));
        var saved = Assert.Single(Assert.Single(f.Referees.Ratings).Clips);
        Assert.Equal((clip.Id, RefereeCallVerdict.Wrong, RefereeCallKind.Penalty, 67, "Agarrón dentro del área"), (saved.ClipId, saved.Verdict, saved.Call, saved.Minute, saved.Note));
        var shown = Assert.Single(Assert.Single(Assert.Single(rating.Officials).TeamRatings).Clips);
        Assert.Equal((saved.Id, HighlightClipStatus.Pending, false, false), (shown.Id, shown.Status, shown.HasPoster, shown.Hidden));
    }

    [Fact]
    public async Task A_rating_clip_reuses_a_stretch_already_cut_and_takes_no_more_space()
    {
        var f = new Fixture { Stored = StorageUnits.Gb(10) };
        await f.Create(f.CoachUser);
        f.Render(f.Clips.Items.Single(), "clubs/cd-vallobin/jugadas/golazo.mp4", sizeBytes: StorageUnits.Gb(1));

        await f.RateWithClips(f.ClubUser, f.Clip(754.34m, 769m));

        var clip = Assert.Single(f.Clips.Items);
        Assert.Equal(clip.Id, Assert.Single(Assert.Single(f.Referees.Ratings).Clips).ClipId);
        Assert.Equal(StorageUnits.Gb(11), (await f.Space.DescribeAsync(f.Club, f.License, default)).UsedBytes);
    }

    [Fact]
    public async Task Rating_clips_come_only_from_the_video_of_that_match_uploaded_by_the_team()
    {
        var f = new Fixture();
        var rival = Club.Register(Guid.NewGuid(), "Real Titánico", f.Clock.GetUtcNow());
        rival.AddTeam(f.Rival.Id, f.Clock.GetUtcNow());
        f.OtherClubs.Add(rival);

        var foreign = await Assert.ThrowsAsync<ForbiddenException>(() => f.RateWithClips(new User(rival.UserId, ClubId: rival.Id), f.Clip(100, 110)));
        Assert.Equal(ErrorCode.RefereeClipVideoInvalid, foreign.Code);

        var twice = await Assert.ThrowsAsync<DomainException>(() => f.RateWithClips(f.ClubUser, f.Clip(100, 110), f.Clip(100.04m, 110)));
        Assert.Equal(ErrorCode.RefereeClipRepeated, twice.Code);
        Assert.Empty(f.Clips.Items);
        Assert.Empty(f.Referees.Ratings);
    }

    [Fact]
    public async Task Rating_clips_that_do_not_fit_in_the_club_space_save_neither_clip_nor_rating()
    {
        var f = new Fixture { Stored = StorageUnits.Gb(50) };

        var error = await Assert.ThrowsAsync<ConflictException>(() => f.RateWithClips(f.ClubUser, f.Clip(100, 110)));

        Assert.Equal(ErrorCode.VideoClubStorageFull, error.Code);
        Assert.Empty(f.Clips.Items);
        Assert.Empty(f.Referees.Ratings);
        Assert.Contains(f.Alerts, a => a.Kind == AlertKind.VideoStorageLow);
    }

    [Fact]
    public async Task A_clip_attached_to_a_rating_stays_although_the_play_is_deleted_and_counts_for_the_club()
    {
        var f = new Fixture { Stored = StorageUnits.Gb(10) };
        var play = await f.Create(f.CoachUser);
        f.Render(f.Clips.Items.Single(), "clubs/cd-vallobin/jugadas/golazo.mp4", sizeBytes: StorageUnits.Gb(1));
        await f.RateWithClips(f.ClubUser, f.Clip(754.34m, 769m));

        await f.Delete(f.CoachUser).Handle(new(play.Id), default);
        f.Clock.Advance(TimeSpan.FromHours(25));

        Assert.Equal(0, await f.Renderer().PurgeUnusedAsync(default));
        Assert.Single(f.Clips.Items);
        Assert.Empty(f.DeletedFiles);
        Assert.Equal(StorageUnits.Gb(11), (await f.Space.DescribeAsync(f.Club, f.License, default)).UsedBytes);
    }

    [Fact]
    public async Task Anyone_watches_a_ready_rating_clip_until_the_administration_withdraws_it()
    {
        var f = new Fixture();
        await f.RateWithClips(f.ClubUser, f.Clip(100, 112));
        var file = f.Clips.Items.Single();
        var attached = Assert.Single(Assert.Single(f.Referees.Ratings).Clips);

        var early = await Assert.ThrowsAsync<ConflictException>(() => f.OpenRefereeClip(attached.Id));
        Assert.Equal(ErrorCode.RefereeClipNotReady, early.Code);

        f.Render(file, "clubs/cd-vallobin/jugadas/penalti.mp4");
        var stream = await f.OpenRefereeClip(attached.Id);
        Assert.Equal(new Uri("https://r2.example/clubs/cd-vallobin/jugadas/penalti.mp4"), stream.Redirect);

        f.Referees.Ratings.Single().HideClip(attached.Id, Guid.NewGuid(), f.Clock.GetUtcNow());
        var hidden = await Assert.ThrowsAsync<NotFoundException>(() => f.OpenRefereeClip(attached.Id));
        Assert.Equal(ErrorCode.RefereeClipNotFound, hidden.Code);
    }

    private sealed record User(Guid? UserId, Guid? PlayerId = null, Guid? CoachId = null, Guid? ClubId = null) : ICurrentUser
    {
        public bool IsAuthenticated => true;
        public AccountType? AccountType => PlayerId != null ? Abstractions.Identity.AccountType.Player
            : CoachId != null ? Abstractions.Identity.AccountType.Coach
            : Abstractions.Identity.AccountType.Club;
    }

    private sealed class Fixture
    {
        public const long VideoBytes = 2_700_000_000;

        public Clock Clock { get; } = new(new DateTimeOffset(2026, 12, 6, 18, 0, 0, TimeSpan.Zero));
        public Club Club { get; }
        public AccountLicense License { get; }
        public Team Team { get; } = Team.Create("CD Vallobín", "VAL", null);
        public Team Rival { get; } = Team.Create("Real Titánico", "TIT", null);
        public Coach Uploader { get; }
        public Coach Assistant { get; }
        public Player PelayoAccount { get; }
        public Player IyanAccount { get; }
        public Match Played { get; }
        public Squad Squad { get; }
        public SquadPlayer Pelayo { get; }
        public SquadPlayer Iyan { get; }
        public SquadPlayer Xuan { get; }
        public MatchVideo Video { get; }
        public MemoryClips Clips { get; } = new();
        public MemoryHighlights Highlights { get; } = new();
        public InMemoryRefereeStore Referees { get; } = new();
        public List<Club> OtherClubs { get; } = [];
        public List<Alert> Alerts { get; } = [];
        public List<Squad> OtherSquads { get; } = [];
        public List<AccountLicense> OwnLicenses { get; } = [];
        public LicensingSettings Settings { get; }
        public List<string> DeletedFiles { get; } = [];
        public List<string> Published { get; } = [];
        public FakeClipper Clipper { get; } = new();
        public MemoryVideoTickets Tickets { get; }
        public ClubVideoSpace Space { get; }
        public long Stored { get; set; }
        public int Wakes { get; private set; }

        public User CoachUser => new(Uploader.UserId, CoachId: Uploader.Id);
        public User AssistantUser => new(Assistant.UserId, CoachId: Assistant.Id);
        public User PelayoUser => new(PelayoAccount.UserId, PlayerId: PelayoAccount.Id);
        public User ClubUser => new(Club.UserId, ClubId: Club.Id);

        private readonly IOptions<HighlightOptions> _options;
        private readonly string _work = Path.Combine(Path.GetTempPath(), "tt-jugadas-" + Guid.NewGuid().ToString("N"));

        public Fixture(int perPlayer = LicensingSettings.DefaultHighlightsPerPlayer, int perAccount = LicensingSettings.DefaultHighlightsPerAccount)
        {
            var now = Clock.GetUtcNow();
            _options = Options.Create(new HighlightOptions { MaxAttempts = 2 });
            Clips.Holders = Highlights;
            Clips.Ratings = Referees;
            Highlights.Clips = Clips;
            Settings = LicensingSettings.CreateDefault(now);
            Settings.Update(Settings.Currency, Settings.TrialDays, Settings.TrialStaffSeats, Settings.MaxStaffSeats, Settings.ExpiryAlertDays,
                Settings.Prices.Select(p => new LicensePriceTerms(p.Item, p.MonthlyPriceCents, p.YearlyPriceCents, null, null)).ToList(), now,
                highlightsPerPlayer: perPlayer, highlightsPerAccount: perAccount);
            Club = Club.Register(Guid.NewGuid(), "CD Vallobín", now);
            Club.AddTeam(Team.Id, now);
            License = AccountLicense.StartForClub(Club.Id, DateOnly.FromDateTime(now.UtcDateTime), 30, now);
            Uploader = Coach.Register(Guid.NewGuid(), "Abel Pablo", now);
            Assistant = Coach.Register(Guid.NewGuid(), "Nel Ayudante", now);
            PelayoAccount = Player.Register(Guid.NewGuid(), "Pelayo Fernández", Position.Forward, null, now);
            IyanAccount = Player.Register(Guid.NewGuid(), "Iyán Suárez", Position.Midfielder, null, now);

            var competition = Competition.Create("Liga", "Primera", CompetitionLevel.Regional, 1, null, "Asturias", null);
            var season = competition.AddSeason("2026/2027", new(2026, 8, 1), new(2027, 6, 30), null);
            Played = Match.Schedule(season.Id, 1, Team.Id, Rival.Id, now.AddDays(-2), null, null);

            Squad = Squad.Create(Team.Id, season.Id, Uploader.Id, now);
            Squad.AddStaff(Assistant.Id, StaffRole.AssistantCoach, now);
            Pelayo = Squad.LinkPlayer(Squad.AddPlayer("Pelayo Fernández", Position.Forward, null, null, now).Id, PelayoAccount.Id);
            Iyan = Squad.LinkPlayer(Squad.AddPlayer("Iyán Suárez", Position.Midfielder, null, null, now).Id, IyanAccount.Id);
            Xuan = Squad.AddPlayer("Xuan Sin Cuenta", Position.Defender, null, null, now);

            // 90 minutos en 2,7 GB: unos 500 KB por segundo.
            Video = MatchVideo.Upload(Squad.Id, Team.Id, Played.Id, season.Id, Uploader.Id, VideoPart.Full, "CD Vallobín vs Real Titánico 04-12-2026",
                "partido.mp4", "video/mp4", VideoBytes, "clubs/cd-vallobin/partido.mp4", now);
            Video.StartProcessing(now);
            Video.KeepOriginal(5400, 1080, now);

            // La caché caduca las entradas con el reloj de verdad: el ticket tiene que salir con ese mismo reloj (con el de la prueba,
            // fijo en el pasado, caducaba al crearse en cuanto pasaban unas horas desde esa fecha).
            Tickets = new MemoryVideoTickets(new MemoryCache(new MemoryCacheOptions()), Options.Create(new VideoOptions()), TimeProvider.System);
            Space = new ClubVideoSpace(VideoStore, UploadStore, Clips, TeamStore, Catalog, Clock);
        }

        public Task<HighlightDto> Create(User user, IReadOnlyList<Guid>? players = null, decimal start = 754.34m, decimal end = 769m, bool send = false) =>
            new CreateHighlightHandler(user, VideoStore, SquadStore, ClubStore, CoachStore, Clips, Highlights, Sending, Cards(user), Gate, Space,
                    StorageAlerts, Signal, Allowances, Unit, Clock)
                .Handle(new CreateHighlightCommand(Video.Id, start, end, "Golazo de Pelayo", HighlightKind.Goal, HighlightOrigin.Manual, players ?? [], send), default);

        public SendHighlightHandler Send(User user) => new(user, Highlights, Clips, SquadStore, ClubStore, CoachStore, Sending, Unit, Clock);

        public GetHighlightRecipientsHandler Recipients(User user) => new(user, Highlights, Clips, SquadStore, ClubStore, PlayerStore, Allowances, Clock);

        public Task<HighlightQuotaDto> Quota(User user) =>
            new GetMyHighlightQuotaHandler(user, SquadStore, ClubStore, Gate, Allowances).Handle(new(), default);

        public HighlightCoverRelease Release() => new(Highlights, ClubStore, SquadStore, AlertStore, Catalog);

        public GetClubHighlightsHandler ClubView() => new(ClubUser, ClubStore, SquadStore, TeamStore, PlayerStore, Highlights, Cards(ClubUser), Catalog);

        public void GiveOwnLicense(Player player) =>
            OwnLicenses.Add(AccountLicense.StartForPlayer(player.Id, DateOnly.FromDateTime(Clock.GetUtcNow().UtcDateTime), 30, Clock.GetUtcNow()));

        public DeleteHighlightHandler Delete(User user) => new(user, Highlights, Clips, Storage, Unit);

        public IssueHighlightTicketHandler IssueTicket(User user) => new(user, Highlights, Clips, ClubStore, Tickets);

        public OpenHighlightStreamHandler OpenStream() => new(Tickets, Highlights, Clips, Storage);

        public GetClubStorageHandler StorageReport() =>
            new(ClubUser, ClubStore, Gate, TeamStore, MatchStore, CoachStore, VideoStore, UploadStore, Clips, Catalog, Clock);

        public IssueClubClipTicketHandler IssueClubClipTicket(User user) => new(user, ClubStore, Clips, Tickets);

        public OpenClubClipStreamHandler OpenClubClip() => new(Tickets, Clips, Storage);

        public GetClubClipPosterHandler ClubClipPoster(User user) => new(user, ClubStore, Clips);

        public ListMyHighlightsHandler List(User user) => new(user, Highlights, Cards(user));

        public HighlightRenderer Renderer() => new(Clips, VideoStore, MatchStore, TeamStore, ClubStore, Storage, Clipper, _options, Unit, Clock,
            NullLogger<HighlightRenderer>.Instance);

        public RefereeClipRequest Clip(
            decimal start, decimal end, RefereeCallVerdict verdict = RefereeCallVerdict.Wrong, RefereeCallKind call = RefereeCallKind.Foul,
            int? minute = null, string? note = null) => new(Video.Id, start, end, verdict, call, minute, note);

        // La nota al árbitro del partido con jugadas, en nombre del equipo de la cuenta (el partido ya jugado).
        public Task<MatchOfficialsDto> RateWithClips(User user, params RefereeClipRequest[] clips)
        {
            var now = Clock.GetUtcNow();
            if (Played.Status != MatchStatus.Played) Played.RecordResult(0, 1, now);
            if (Referees.Officials.Count == 0)
            {
                var referee = Referee.Create("Ovalle Arias, Samuel", null, now);
                Referees.Referees.Add(referee);
                Referees.Officials.Add(MatchOfficial.Assign(Played.Id, referee.Id, OfficialRole.Referee, "asturfutbol", now));
            }
            var attacher = new RefereeClipAttacher(VideoStore, Clips, ClubStore, Gate, Space, StorageAlerts, Unit, Clock);
            return new RateRefereeHandler(user, Gate, MatchStore, ClubStore, SquadStore, CoachStore, Referees, attacher, Officials(user), Unit, Clock)
                .Handle(new RateRefereeCommand(Played.Id, Referees.Referees[0].Id, 3, null, Confirmed: true, Clips: clips), default);
        }

        public Task<VideoStreamDto> OpenRefereeClip(Guid ratingClipId) =>
            new OpenRefereeClipStreamHandler(Referees, Clips, Storage).Handle(new(ratingClipId), default);

        private MatchOfficialsBuilder Officials(User user) =>
            new(user, Gate, TeamStore, ClubStore, SquadStore, Referees, Competitions, new RefereeClipCards(Clips), Clock);

        private ICompetitionStore Competitions => Stub<ICompetitionStore>((method, _) => method == nameof(ICompetitionStore.GetBySeasonAsync)
            ? Task.FromResult<Competition?>(null)
            : throw new NotSupportedException(method));

        // Lo que deja el recortador al terminar, sin pasar por ffmpeg.
        public void Render(HighlightClip clip, string key, long sizeBytes = 4_000_000)
        {
            clip.StartRendering(Clock.GetUtcNow());
            clip.Rendered(key, sizeBytes, 720, Clock.GetUtcNow());
        }

        private HighlightCards Cards(User user) => new(Clips, MatchStore, TeamStore, SquadStore, ClubStore, user, Clock);

        private HighlightSending Sending => new(Highlights, PlayerStore, AlertStore, TeamStore, MatchStore, Allowances);

        private HighlightAllowances Allowances => new(Highlights, LicenseStore, Catalog, Clock);

        private ILicenseStore LicenseStore => Stub<ILicenseStore>((method, args) => method switch
        {
            nameof(ILicenseStore.GetByPlayersAsync) => Task.FromResult<IReadOnlyList<AccountLicense>>(
                OwnLicenses.Where(l => ((IReadOnlyCollection<Guid>)args![0]!).Contains(l.PlayerId!.Value)).ToList()),
            _ => throw new NotSupportedException(method),
        });

        private VideoStorageAlerts StorageAlerts => new(AlertStore, Space, ClubStore,
            Stub<ILicenseStore>((method, _) => throw new NotSupportedException(method)), Clock);

        private IHighlightRenderSignal Signal => Stub<IHighlightRenderSignal>((method, _) => method == nameof(IHighlightRenderSignal.Wake)
            ? Wake()
            : throw new NotSupportedException(method));

        private IMatchVideoStore VideoStore => Stub<IMatchVideoStore>((method, args) => method switch
        {
            nameof(IMatchVideoStore.GetByIdAsync) => Task.FromResult((Guid)args![0]! == Video.Id ? Video : null),
            nameof(IMatchVideoStore.SizeByTeamAsync) => Task.FromResult<IReadOnlyDictionary<Guid, long>>(new Dictionary<Guid, long> { [Team.Id] = Stored }),
            nameof(IMatchVideoStore.GetByTeamsAsync) => Task.FromResult<IReadOnlyList<MatchVideo>>(
                !Video.IsDeleted && ((IReadOnlyCollection<Guid>)args![0]!).Contains(Video.TeamId) ? [Video] : []),
            _ => throw new NotSupportedException(method),
        });

        private IVideoUploadStore UploadStore => Stub<IVideoUploadStore>((method, _) => method == nameof(IVideoUploadStore.GetOpenByTeamsAsync)
            ? Task.FromResult<IReadOnlyList<OpenVideoUpload>>([])
            : throw new NotSupportedException(method));

        private ISquadStore SquadStore => Stub<ISquadStore>((method, args) => method switch
        {
            nameof(ISquadStore.GetByIdAsync) => Task.FromResult((Guid)args![0]! == Squad.Id ? Squad : null),
            nameof(ISquadStore.GetByIdsAsync) => Task.FromResult<IReadOnlyList<Squad>>(((IEnumerable<Guid>)args![0]!).Contains(Squad.Id) ? [Squad] : []),
            nameof(ISquadStore.GetByPlayerAsync) => Task.FromResult(AllSquads.FirstOrDefault(s => s.IsMember((Guid)args![0]!))),
            nameof(ISquadStore.GetAllByPlayerAsync) => Task.FromResult<IReadOnlyList<Squad>>(
                AllSquads.Where(s => s.Players.Any(p => p.PlayerId == (Guid)args![0]!)).ToList()),
            nameof(ISquadStore.GetByTeamIdsAsync) => Task.FromResult<IReadOnlyList<Squad>>(
                AllSquads.Where(s => ((IEnumerable<Guid>)args![0]!).Contains(s.TeamId)).ToList()),
            _ => throw new NotSupportedException(method),
        });

        private IEnumerable<Squad> AllSquads => OtherSquads.Prepend(Squad);

        private IEnumerable<Club> AllClubs => OtherClubs.Prepend(Club);

        private IClubStore ClubStore => Stub<IClubStore>((method, args) => method switch
        {
            nameof(IClubStore.GetByTeamAsync) => Task.FromResult(AllClubs.FirstOrDefault(c => c.Manages((Guid)args![0]!))),
            nameof(IClubStore.GetByIdsAsync) => Task.FromResult<IReadOnlyList<Club>>([Club]),
            nameof(IClubStore.GetByIdAsync) => Task.FromResult(AllClubs.FirstOrDefault(c => c.Id == (Guid)args![0]!)),
            nameof(IClubStore.GetByUserIdAsync) => Task.FromResult(AllClubs.FirstOrDefault(c => c.UserId == (Guid)args![0]!)),
            _ => throw new NotSupportedException(method),
        });

        private ICoachStore CoachStore => Stub<ICoachStore>((method, args) => method switch
        {
            nameof(ICoachStore.GetByUserIdAsync) => Task.FromResult(new[] { Uploader, Assistant }.FirstOrDefault(c => c.UserId == (Guid)args![0]!)),
            nameof(ICoachStore.GetByIdsAsync) => Task.FromResult<IReadOnlyList<Coach>>(
                new[] { Uploader, Assistant }.Where(c => ((IEnumerable<Guid>)args![0]!).Contains(c.Id)).ToList()),
            _ => throw new NotSupportedException(method),
        });

        private IPlayerStore PlayerStore => Stub<IPlayerStore>((method, args) => method switch
        {
            nameof(IPlayerStore.GetByIdsAsync) => Task.FromResult<IReadOnlyList<Player>>(
                new[] { PelayoAccount, IyanAccount }.Where(p => ((IEnumerable<Guid>)args![0]!).Contains(p.Id)).ToList()),
            _ => throw new NotSupportedException(method),
        });

        private ITeamStore TeamStore => Stub<ITeamStore>((method, _) => method switch
        {
            nameof(ITeamStore.GetByIdsAsync) => Task.FromResult<IReadOnlyList<Team>>([Team, Rival]),
            _ => throw new NotSupportedException(method),
        });

        private IMatchStore MatchStore => Stub<IMatchStore>((method, args) => method switch
        {
            nameof(IMatchStore.GetByIdAsync) => Task.FromResult((Guid)args![0]! == Played.Id ? Played : null),
            nameof(IMatchStore.GetByIdsAsync) => Task.FromResult<IReadOnlyList<Match>>(((IEnumerable<Guid>)args![0]!).Contains(Played.Id) ? [Played] : []),
            _ => throw new NotSupportedException(method),
        });

        private IAlertStore AlertStore => Stub<IAlertStore>((method, args) => method switch
        {
            nameof(IAlertStore.GetForAsync) => Task.FromResult<IReadOnlyList<Alert>>(Alerts.Where(a => a.ClubId == (Guid?)args![0]).ToList()),
            nameof(IAlertStore.Add) => AddAlert((Alert)args![0]!),
            _ => throw new NotSupportedException(method),
        });

        private ILicenseGate Gate => Stub<ILicenseGate>((method, _) => method switch
        {
            nameof(ILicenseGate.EnsureForClubAsync) => Task.FromResult(License),
            nameof(ILicenseGate.IsViewerLicensedAsync) => Task.FromResult(true),
            nameof(ILicenseGate.StatusForTeamAsync) => Task.FromResult(License.StatusOn(SquadAccess.Today(Clock))),
            _ => throw new NotSupportedException(method),
        });

        private ILicensingCatalog Catalog => Stub<ILicensingCatalog>((method, _) => method == nameof(ILicensingCatalog.GetAsync)
            ? Task.FromResult(Settings)
            : throw new NotSupportedException(method));

        // Un almacén de mentira: el archivo de trabajo es un archivo temporal y lo publicado sale con un enlace firmado.
        private IVideoStorage Storage => Stub<IVideoStorage>((method, args) => method switch
        {
            nameof(IVideoStorage.NewWorkFile) => NewWorkFile((string)args![0]!),
            nameof(IVideoStorage.DiscardWorkFile) => Discard((string)args![0]!),
            nameof(IVideoStorage.ProcessingLinkAsync) => Task.FromResult<Uri?>(new Uri($"https://r2.example/{args![0]}?firma")),
            nameof(IVideoStorage.LocalCopyAsync) => Task.FromResult(new VideoLocalCopy(Path.Combine(_work, "partido.mp4"))),
            nameof(IVideoStorage.PublishAsync) => Task.FromResult(Publish((VideoObjectName)args![1]!)),
            nameof(IVideoStorage.DirectLinkAsync) => Task.FromResult<Uri?>(new Uri($"https://r2.example/{args![0]}")),
            nameof(IVideoStorage.DeleteAsync) => DeleteFile((string)args![0]!),
            _ => throw new NotSupportedException(method),
        });

        private IUnitOfWork Unit => Stub<IUnitOfWork>((_, _) => Task.FromResult(1));

        private Task DeleteFile(string key)
        {
            DeletedFiles.Add(key);
            return Task.CompletedTask;
        }

        private object? Wake()
        {
            Wakes++;
            return null;
        }

        private object? AddAlert(Alert alert)
        {
            Alerts.Add(alert);
            return null;
        }

        private string NewWorkFile(string extension)
        {
            Directory.CreateDirectory(_work);
            return Path.Combine(_work, Guid.NewGuid().ToString("N") + extension);
        }

        private static object? Discard(string file)
        {
            File.Delete(file);
            return null;
        }

        private string Publish(VideoObjectName name)
        {
            var key = $"{name.Folder}/{name.Stem}-1a2b3c4d5e6f{name.Extension}";
            Published.Add(key);
            return key;
        }
    }

    public sealed class FakeClipper : IVideoClipper
    {
        public bool Fail { get; set; }
        public double LastStart { get; private set; }
        public double LastSeconds { get; private set; }

        public bool IsAvailable => true;

        public async Task<ClipResult> CutAsync(string source, string output, double startSeconds, double seconds, TranscodeProfile profile, CancellationToken cancellationToken)
        {
            if (Fail) throw new VideoTranscodeException("ffmpeg salió con 1");
            (LastStart, LastSeconds) = (startSeconds, seconds);
            await File.WriteAllBytesAsync(output, new byte[2048], cancellationToken);
            return new ClipResult(2048, seconds, profile.MaxHeight ?? 1080);
        }

        public Task<byte[]> PosterAsync(string clip, string workFile, double atSeconds, int height, CancellationToken cancellationToken) =>
            Task.FromResult<byte[]>([0xFF, 0xD8, 0xFF, 0xD9]);
    }

    public sealed class MemoryClips : IHighlightClipStore
    {
        public List<HighlightClip> Items { get; } = [];
        public MemoryHighlights Holders { get; set; } = null!;
        // Las notas a los árbitros cuyas jugadas usan los recortes.
        internal InMemoryRefereeStore? Ratings { get; set; }
        public Dictionary<Guid, HighlightPoster> Posters { get; } = [];

        public Task<HighlightClip?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(Items.FirstOrDefault(c => c.Id == id));

        public Task<IReadOnlyList<HighlightClip>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<HighlightClip>>(Items.Where(c => ids.Contains(c.Id)).ToList());

        public Task<HighlightClip?> FindAsync(Guid videoId, decimal startSeconds, decimal endSeconds, CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.FirstOrDefault(c => c.VideoId == videoId && c.StartSeconds == startSeconds && c.EndSeconds == endSeconds));

        public Task<HighlightClip?> GetNextPendingAsync(int maxAttempts, CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.Where(c => c.AwaitsRendering(maxAttempts)).OrderBy(c => c.CreatedAt).FirstOrDefault());

        public Task<IReadOnlyList<HighlightClip>> GetRenderingAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<HighlightClip>>(Items.Where(c => c.Status == HighlightClipStatus.Rendering).ToList());

        public Task<IReadOnlyList<HighlightClip>> GetUnusedAsync(DateTimeOffset olderThan, int take, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<HighlightClip>>(Items.Where(c => c.CreatedAt < olderThan && c.Status != HighlightClipStatus.Rendering).Take(take).ToList());

        public Task<IReadOnlyDictionary<Guid, long>> SizeByTeamAsync(IReadOnlyCollection<Guid>? teamIds, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, long>>(Counted
                .Where(c => teamIds is null || teamIds.Contains(c.TeamId))
                .GroupBy(c => c.TeamId)
                .ToDictionary(g => g.Key, g => g.Sum(c => c.SizeBytes)));

        public Task<int> CountByTeamsAsync(IReadOnlyCollection<Guid> teamIds, CancellationToken cancellationToken = default) =>
            Task.FromResult(Counted.Count(c => teamIds.Contains(c.TeamId)));

        public Task<IReadOnlyList<CountedClip>> GetCountedByTeamsAsync(IReadOnlyCollection<Guid> teamIds, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<CountedClip>>(Counted
                .Where(c => teamIds.Contains(c.TeamId))
                .Select(c => new CountedClip(
                    c,
                    Holders.Items
                        .Where(h => h.ClipId == c.Id && h.CoveredByClubId is not null)
                        .OrderByDescending(h => h.OwnerCoachId is not null).ThenBy(h => h.CreatedAt)
                        .Select(h => new CountedClipHolder(h.Title, h.Kind, h.OwnerCoachId is not null, h.CreatedAt))
                        .ToList(),
                    Ratings?.Ratings.Count(r => r.Clips.Any(x => x.ClipId == c.Id)) ?? 0))
                .ToList());

        public Task<bool> IsInUseAsync(Guid clipId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Holders.Items.Any(h => h.ClipId == clipId) || Attached(clipId));

        public Task<bool> CountsForClubAsync(Guid clipId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Holders.Items.Any(h => h.ClipId == clipId && h.CoveredByClubId is not null) || Attached(clipId));

        private bool Attached(Guid clipId) => Ratings?.Ratings.Any(r => r.Clips.Any(c => c.ClipId == clipId)) == true;

        private IEnumerable<HighlightClip> Counted =>
            Items.Where(c => c.IsReady && (Holders.Items.Any(h => h.ClipId == c.Id && h.CoveredByClubId is not null) || Attached(c.Id)));

        public Task<IReadOnlyList<string>> GetStorageKeysAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<string>>(Items.Where(c => c.StorageKey is not null).Select(c => c.StorageKey!).ToList());

        public Task<HighlightPoster?> GetPosterAsync(Guid clipId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Posters.GetValueOrDefault(clipId));

        public void Add(HighlightClip clip) => Items.Add(clip);

        public void AddPoster(HighlightPoster poster) => Posters[poster.ClipId] = poster;

        public void Remove(HighlightClip clip) => Items.Remove(clip);
    }

    public sealed class MemoryHighlights : IHighlightStore
    {
        public List<Highlight> Items { get; } = [];
        public MemoryClips Clips { get; set; } = null!;

        public Task<Highlight?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(Items.FirstOrDefault(h => h.Id == id));

        public Task<IReadOnlyList<Highlight>> GetByOwnerAsync(Guid ownerUserId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Highlight>>(Items.Where(h => h.OwnerUserId == ownerUserId).ToList());

        public Task<IReadOnlyList<Highlight>> GetByClipAsync(Guid clipId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Highlight>>(Items.Where(h => h.ClipId == clipId).ToList());

        public Task<IReadOnlyDictionary<Guid, HighlightCount>> CountAsync(
            IReadOnlyCollection<Guid> ownerUserIds, Guid? clubId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, HighlightCount>>(ownerUserIds.Distinct().ToDictionary(id => id, id => new HighlightCount(
                Items.Count(h => h.OwnerUserId == id), Items.Count(h => h.OwnerUserId == id && clubId is not null && h.CoveredByClubId == clubId))));

        public Task<HighlightClubCover> CountCoveredByClubAsync(Guid clubId, CancellationToken cancellationToken = default) =>
            Task.FromResult(new HighlightClubCover(
                Items.Count(h => h.CoveredByClubId == clubId && h.OwnerPlayerId is not null),
                Items.Count(h => h.CoveredByClubId == clubId && h.OwnerPlayerId is null)));

        public Task<IReadOnlyList<Highlight>> GetCoveredByClubAsync(Guid ownerPlayerId, Guid clubId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Highlight>>(Items.Where(h => h.OwnerPlayerId == ownerPlayerId && h.CoveredByClubId == clubId).ToList());

        public Task<IReadOnlyList<Highlight>> GetOfPlayersByTeamsAsync(IReadOnlyCollection<Guid> teamIds, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Highlight>>(Items
                .Where(h => h.OwnerPlayerId is not null && Clips.Items.Any(c => c.Id == h.ClipId && teamIds.Contains(c.TeamId)))
                .ToList());

        public void Add(Highlight highlight) => Items.Add(highlight);

        public void Remove(Highlight highlight) => Items.Remove(highlight);
    }

    public sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan by) => _now += by;
    }

    private static T Stub<T>(Func<string, object?[]?, object?> call) where T : class
    {
        var stub = DispatchProxy.Create<T, ClubAsStaffTests.StoreProxy>();
        ((ClubAsStaffTests.StoreProxy)(object)stub).Call = call;
        return stub;
    }
}
