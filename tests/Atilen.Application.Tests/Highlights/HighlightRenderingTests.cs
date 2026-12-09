using Atilen.Domain.Highlights;

namespace Atilen.Application.Tests.Highlights;

// El recorte de las jugadas: cortarlas, reintentar los fallos y purgar las que nadie guarda.
public class HighlightRenderingTests
{
    [Fact]
    public async Task The_renderer_cuts_the_stretch_publishes_it_next_to_the_club_videos_and_keeps_the_poster()
    {
        var f = new HighlightFixture();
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
        var f = new HighlightFixture();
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
        var f = new HighlightFixture();
        await f.Create(f.CoachUser);
        f.Render(f.Clips.Items.Single(), "clubs/cd-vallobin/jugadas/golazo.mp4");
        f.Highlights.Items.Clear();

        Assert.Equal(0, await f.Renderer().PurgeUnusedAsync(default));
        f.Clock.Advance(TimeSpan.FromHours(25));
        Assert.Equal(1, await f.Renderer().PurgeUnusedAsync(default));

        Assert.Empty(f.Clips.Items);
        Assert.Equal(["clubs/cd-vallobin/jugadas/golazo.mp4"], f.DeletedFiles);
    }
}
