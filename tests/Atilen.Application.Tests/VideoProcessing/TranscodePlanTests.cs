using Atilen.Application.Abstractions.Videos;
using Atilen.Application.Videos.Processing;

namespace Atilen.Application.Tests.VideoProcessing;

public class TranscodePlanTests
{
    private static readonly VideoProcessingOptions Options = new();

    [Fact]
    public void Heavy_phone_recording_at_1080p_is_sampled_first_without_changing_its_resolution()
    {
        var decision = TranscodePlan.Decide(new VideoProbe(5760, 1920, 1080, 8_200_000, "h264", "aac", "mov,mp4,m4a,3gp,3g2,mj2"), Options);

        var sample = Assert.IsType<TranscodeDecision.Sample>(decision);
        Assert.Null(sample.Profile.MaxHeight);
        Assert.Equal(22, sample.Profile.Crf);
        Assert.Equal("medium", sample.Profile.Preset);
    }

    [Fact]
    public void Short_clips_and_disabled_sampling_go_straight_to_compression()
    {
        var shortClip = new VideoProbe(120, 1920, 1080, 8_200_000, "h264", "aac", "mp4");
        var match = new VideoProbe(5760, 1920, 1080, 8_200_000, "h264", "aac", "mp4");

        Assert.IsType<TranscodeDecision.Transcode>(TranscodePlan.Decide(shortClip, Options));
        Assert.IsType<TranscodeDecision.Transcode>(TranscodePlan.Decide(match, new VideoProcessingOptions { SampleCount = 0 }));
    }

    [Fact]
    public void Samples_are_spread_over_the_video_away_from_its_ends()
    {
        var starts = TranscodePlan.SampleStarts(4000, Options);
        Assert.Equal([990d, 1990d, 2990d], starts);
    }

    [Theory]
    [InlineData(5_200_000, 4_900_000, "comprimirlo solo ahorraría un 6 %")]
    [InlineData(5_200_000, 5_600_000, "comprimirlo no lo haría más ligero")]
    public void A_compression_that_barely_saves_space_keeps_the_original(long original, long sampled, string reason)
    {
        var probe = new VideoProbe(5760, 1920, 1080, original, "h264", "aac", "mp4");
        var profile = new TranscodeProfile(22, "medium", null, 128);

        Assert.Equal(reason, Assert.IsType<TranscodeDecision.Keep>(TranscodePlan.AfterSample(probe, sampled, profile, Options)).Reason);
    }

    [Fact]
    public void A_compression_that_saves_at_least_a_quarter_goes_ahead()
    {
        var probe = new VideoProbe(5760, 1920, 1080, 8_000_000, "h264", "aac", "mp4");
        var profile = new TranscodeProfile(22, "medium", null, 128);

        Assert.Same(profile, Assert.IsType<TranscodeDecision.Transcode>(TranscodePlan.AfterSample(probe, 6_000_000, profile, Options)).Profile);
        Assert.Equal(25, TranscodePlan.SavingPercent(probe, 6_000_000));
    }

    [Fact]
    public void Already_light_h264_mp4_is_kept_as_uploaded()
    {
        var decision = TranscodePlan.Decide(new VideoProbe(5760, 1920, 1080, 3_500_000, "h264", "aac", "mov,mp4,m4a,3gp,3g2,mj2"), Options);
        Assert.IsType<TranscodeDecision.Keep>(decision);
    }

    [Fact]
    public void Anything_above_the_maximum_height_is_scaled_down_to_it()
    {
        var decision = TranscodePlan.Decide(new VideoProbe(5760, 3840, 2160, 3_000_000, "h264", "aac", "mov,mp4,m4a,3gp,3g2,mj2"), Options);
        Assert.Equal(1080, Assert.IsType<TranscodeDecision.Transcode>(decision).Profile.MaxHeight);
    }

    [Fact]
    public void Other_codecs_or_containers_are_converted_even_when_light()
    {
        Assert.IsType<TranscodeDecision.Transcode>(TranscodePlan.Decide(new VideoProbe(60, 1280, 720, 2_000_000, "vp9", "opus", "matroska,webm"), Options));
        Assert.IsType<TranscodeDecision.Transcode>(TranscodePlan.Decide(new VideoProbe(60, 1280, 720, 2_000_000, "hevc", "aac", "mov,mp4,m4a,3gp,3g2,mj2"), Options));
    }
}
