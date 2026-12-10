using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Highlights;
using Atilen.Domain.Videos;

namespace Atilen.Domain.Tests;

public class HighlightClipTests
{
    private static MatchVideo ReadyVideo(int seconds = 5782)
    {
        var video = MatchVideo.Upload(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), VideoPart.Full,
            "Partido", "partido.mp4", "video/mp4", 2048, "file.mp4", TestData.Now);
        video.StartProcessing(TestData.Now);
        video.KeepOriginal(seconds, 1080, TestData.Now);
        return video;
    }

    [Fact]
    public void A_clip_keeps_the_video_match_and_team_and_rounds_to_the_tenth()
    {
        var video = ReadyVideo();

        var clip = HighlightClip.Cut(video, 754.34m, 769.96m, TestData.Now);

        Assert.Equal((video.Id, video.SquadId, video.TeamId, video.MatchId), (clip.VideoId, clip.SquadId, clip.TeamId, clip.MatchId));
        Assert.Equal((754.3m, 770.0m, 15.7m), (clip.StartSeconds, clip.EndSeconds, clip.DurationSeconds));
        Assert.Equal(HighlightClipStatus.Pending, clip.Status);
        Assert.False(clip.IsReady);
    }

    [Theory]
    [InlineData(100, 102.9, ErrorCode.HighlightLength)]
    [InlineData(100, 160.1, ErrorCode.HighlightLength)]
    [InlineData(100, 100, ErrorCode.HighlightRangeInvalid)]
    [InlineData(-1, 10, ErrorCode.HighlightRangeInvalid)]
    [InlineData(5770, 5790, ErrorCode.HighlightRangeInvalid)]
    public void The_range_lasts_between_three_and_sixty_seconds_inside_the_video(double start, double end, string code)
    {
        var video = ReadyVideo(5782);

        var error = Assert.Throws<DomainException>(() => HighlightClip.Cut(video, (decimal)start, (decimal)end, TestData.Now));

        Assert.Equal(code, error.Code);
    }

    [Fact]
    public void The_last_second_of_the_video_is_allowed()
    {
        var clip = HighlightClip.Cut(ReadyVideo(5782), 5760m, 5783m, TestData.Now);

        Assert.Equal(5783m, clip.EndSeconds);
    }

    [Fact]
    public void A_deleted_video_cannot_be_cut()
    {
        var video = ReadyVideo();
        video.Delete(TestData.Now);

        Assert.Equal(ErrorCode.VideoNotFound, Assert.Throws<DomainException>(() => HighlightClip.Cut(video, 10, 20, TestData.Now)).Code);
    }

    [Fact]
    public void A_failed_render_goes_back_to_the_queue_until_the_attempts_run_out()
    {
        var clip = HighlightClip.Cut(ReadyVideo(), 10, 20, TestData.Now);

        clip.StartRendering(TestData.Now);
        clip.Fail("ffmpeg salió con 1", maxAttempts: 2, TestData.Now);
        Assert.True(clip.AwaitsRendering(2));

        clip.StartRendering(TestData.Now);
        clip.Fail("ffmpeg salió con 1", maxAttempts: 2, TestData.Now);
        Assert.Equal((HighlightClipStatus.Failed, 2), (clip.Status, clip.Attempts));
        Assert.False(clip.AwaitsRendering(2));

        clip.Retry();
        Assert.Equal((HighlightClipStatus.Pending, 0, (string?)null), (clip.Status, clip.Attempts, clip.Error));
    }

    [Fact]
    public void A_rendered_clip_is_ready_with_its_file()
    {
        var clip = HighlightClip.Cut(ReadyVideo(), 10, 20, TestData.Now);
        clip.StartRendering(TestData.Now);

        clip.Rendered("clubs/cd-vallobin/jugadas/x.mp4", 4_200_000, 720, TestData.Now);

        Assert.True(clip.IsReady);
        Assert.Equal((4_200_000L, 720), (clip.SizeBytes, clip.Height));
        Assert.Equal(ErrorCode.HighlightClipNotPending, Assert.Throws<DomainException>(() => clip.StartRendering(TestData.Now)).Code);
    }

    [Fact]
    public void Only_a_clip_being_rendered_finishes_or_fails()
    {
        var clip = HighlightClip.Cut(ReadyVideo(), 10, 20, TestData.Now);

        Assert.Equal(ErrorCode.HighlightClipNotRendering, Assert.Throws<DomainException>(() => clip.Rendered("x.mp4", 10, 720, TestData.Now)).Code);
        Assert.Equal(ErrorCode.HighlightClipNotRendering, Assert.Throws<DomainException>(() => clip.Fail("x", 3, TestData.Now)).Code);
    }

    [Fact]
    public void An_interrupted_render_goes_back_without_spending_the_attempt()
    {
        var clip = HighlightClip.Cut(ReadyVideo(), 10, 20, TestData.Now);
        clip.StartRendering(TestData.Now);

        clip.Requeue();

        Assert.Equal((HighlightClipStatus.Pending, 0), (clip.Status, clip.Attempts));
    }

    [Fact]
    public void The_poster_is_a_small_image()
    {
        var clipId = Guid.NewGuid();

        Assert.Equal(clipId, HighlightPoster.For(clipId, [1, 2, 3]).ClipId);
        Assert.Equal(ErrorCode.HighlightPosterInvalid, Assert.Throws<DomainException>(() => HighlightPoster.For(clipId, [])).Code);
        Assert.Equal(ErrorCode.HighlightPosterInvalid,
            Assert.Throws<DomainException>(() => HighlightPoster.For(clipId, new byte[HighlightPoster.MaxBytes + 1])).Code);
    }
}

public class HighlightTests
{
    private static readonly HighlightOwner CoachOwner = HighlightOwner.Coach(Guid.NewGuid(), Guid.NewGuid());
    private static readonly Guid Club = Guid.NewGuid();

    [Fact]
    public void A_highlight_belongs_to_one_coach_or_one_player()
    {
        var both = new HighlightOwner(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var none = new HighlightOwner(Guid.NewGuid(), null, null);

        Assert.Equal(ErrorCode.HighlightOwnerInvalid, Assert.Throws<DomainException>(() => Save(both)).Code);
        Assert.Equal(ErrorCode.HighlightOwnerInvalid, Assert.Throws<DomainException>(() => Save(none)).Code);
        Assert.True(Save(CoachOwner).IsOwnedBy(CoachOwner.UserId));
    }

    [Fact]
    public void Protagonists_are_unique_and_at_most_eleven()
    {
        var player = Guid.NewGuid();

        var highlight = Save(CoachOwner, [player, player, Guid.Empty]);
        Assert.Equal([player], highlight.Players.Select(p => p.SquadPlayerId));

        var twelve = Enumerable.Range(0, Highlight.MaxPlayers + 1).Select(_ => Guid.NewGuid()).ToList();
        Assert.Equal(ErrorCode.HighlightTooManyPlayers, Assert.Throws<DomainException>(() => Save(CoachOwner, twelve)).Code);
    }

    [Fact]
    public void Changing_the_protagonists_keeps_the_ones_that_stay()
    {
        var (first, second, third) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var highlight = Save(CoachOwner, [first, second]);

        highlight.SetPlayers([second, third], TestData.Now);

        Assert.Equal(new HashSet<Guid> { second, third }, highlight.Players.Select(p => p.SquadPlayerId).ToHashSet());
    }

    [Fact]
    public void A_sent_highlight_remembers_who_sent_it()
    {
        var owner = HighlightOwner.Player(Guid.NewGuid(), Guid.NewGuid());

        var coachId = Guid.NewGuid();

        var sent = Highlight.Save(Guid.NewGuid(), owner, "Golazo", HighlightKind.Goal, HighlightOrigin.Sent, [], Club, TestData.Now,
            new HighlightSender(coachId, "Míster Pérez"));

        Assert.Equal(("Míster Pérez", coachId), (sent.SentByName, sent.SentByCoachId));
        Assert.Throws<DomainException>(() =>
            Highlight.Save(Guid.NewGuid(), owner, "Golazo", HighlightKind.Goal, HighlightOrigin.Sent, [], Club, TestData.Now));
    }

    [Fact]
    public void The_club_always_covers_the_coach_and_a_player_may_be_covered_by_his_own_license()
    {
        var player = HighlightOwner.Player(Guid.NewGuid(), Guid.NewGuid());

        Assert.Equal(ErrorCode.HighlightOwnerInvalid,
            Assert.Throws<DomainException>(() => Highlight.Save(Guid.NewGuid(), CoachOwner, "Gol", HighlightKind.Goal, HighlightOrigin.Manual, [], null, TestData.Now)).Code);
        Assert.Null(Highlight.Save(Guid.NewGuid(), player, "Gol", HighlightKind.Goal, HighlightOrigin.Manual, [], null, TestData.Now).CoveredByClubId);
        Assert.Equal(Club, Save(player).CoveredByClubId);
    }

    [Fact]
    public void Leaving_the_club_passes_the_players_plays_to_his_account_but_never_the_coachs()
    {
        var mine = Save(HighlightOwner.Player(Guid.NewGuid(), Guid.NewGuid()));
        var coachs = Save(CoachOwner);

        Assert.False(mine.ReleaseClubCover(Guid.NewGuid(), TestData.Now));
        Assert.True(mine.ReleaseClubCover(Club, TestData.Now));
        Assert.Null(mine.CoveredByClubId);
        Assert.False(coachs.ReleaseClubCover(Club, TestData.Now));
        Assert.Equal(Club, coachs.CoveredByClubId);
    }

    [Fact]
    public void Title_and_kind_are_required()
    {
        Assert.Throws<DomainException>(() => Save(CoachOwner, title: " "));
        Assert.Equal(ErrorCode.HighlightKindInvalid,
            Assert.Throws<DomainException>(() => Highlight.Save(Guid.NewGuid(), CoachOwner, "Gol", (HighlightKind)99, HighlightOrigin.Manual, [], Club, TestData.Now)).Code);
    }

    private static Highlight Save(HighlightOwner owner, IEnumerable<Guid>? players = null, string title = "Golazo de falta") =>
        Highlight.Save(Guid.NewGuid(), owner, title, HighlightKind.Goal, HighlightOrigin.Manual, players ?? [], Club, TestData.Now);
}
