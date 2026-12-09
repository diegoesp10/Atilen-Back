using Atilen.Application.Abstractions.Videos;
using Atilen.Infrastructure.Videos;

namespace Atilen.Application.Tests.VideoProcessing;

public class FfmpegTranscoderTests
{
    [Fact]
    public void Arguments_keep_the_resolution_unless_a_maximum_height_is_given()
    {
        var keep = FfmpegTranscoder.Arguments("in.mp4", "out.mp4", new TranscodeProfile(22, "medium", null, 128)).ToList();
        Assert.DoesNotContain("-vf", keep);
        Assert.Equal("out.mp4", keep[^1]);
        Assert.Contains("+faststart", keep);
        Assert.Equal("22", keep[keep.IndexOf("-crf") + 1]);
        Assert.Equal("medium", keep[keep.IndexOf("-preset") + 1]);
        Assert.Equal("128k", keep[keep.IndexOf("-b:a") + 1]);

        var scaled = FfmpegTranscoder.Arguments("in.mp4", "out.mp4", new TranscodeProfile(22, "medium", 1080, 128)).ToList();
        Assert.Equal("scale=-2:1080", scaled[scaled.IndexOf("-vf") + 1]);
    }

    [Fact]
    public void A_sample_seeks_before_reading_and_a_link_reconnects_if_the_connection_drops()
    {
        const string link = "https://cuenta.r2.cloudflarestorage.com/videos/a.mp4?X-Amz-Signature=abc";
        var args = FfmpegTranscoder.Arguments(link, "work.mp4", new TranscodeProfile(22, "medium", null, 128), 990, 20).ToList();

        Assert.True(args.IndexOf("-ss") < args.IndexOf("-i"));
        Assert.Equal("990", args[args.IndexOf("-ss") + 1]);
        Assert.True(args.IndexOf("-t") > args.IndexOf("-i"));
        Assert.Equal("20", args[args.IndexOf("-t") + 1]);
        Assert.Equal("1", args[args.IndexOf("-reconnect") + 1]);
        Assert.True(args.IndexOf("-rw_timeout") < args.IndexOf("-i"));

        var local = FfmpegTranscoder.Arguments("in.mp4", "out.mp4", new TranscodeProfile(22, "medium", null, 128)).ToList();
        Assert.DoesNotContain("-reconnect", local);
        Assert.DoesNotContain("-ss", local);
    }

    [Fact]
    public void Errors_never_carry_the_signed_link()
    {
        var message = FfmpegTranscoder.Trim("https://cuenta.r2.cloudflarestorage.com/videos/a.mp4?X-Amz-Signature=abc: Server returned 403 Forbidden");

        Assert.DoesNotContain("Signature", message);
        Assert.Equal("(enlace del almacén) Server returned 403 Forbidden", message);
    }

    [Theory]
    [InlineData("out_time_us=120000000", 120d)]
    [InlineData("out_time_ms=1500000", 1.5d)]
    [InlineData("frame=12", null)]
    [InlineData("out_time_us=N/A", null)]
    [InlineData("progress=continue", null)]
    public void Progress_lines_give_the_seconds_already_encoded(string line, double? expected) =>
        Assert.Equal(expected, FfmpegTranscoder.ProgressSeconds(line));

    [Fact]
    public void Probe_output_is_read_from_ffprobe_json()
    {
        const string json = """
            {
              "streams": [
                { "codec_type": "video", "codec_name": "h264", "width": 1920, "height": 1080, "duration": "5781.700000" },
                { "codec_type": "audio", "codec_name": "aac" },
                { "codec_type": "data", "codec_name": "none" }
              ],
              "format": { "format_name": "mov,mp4,m4a,3gp,3g2,mj2", "duration": "5781.733000", "size": "5936714785", "bit_rate": "8213412" }
            }
            """;

        var probe = FfmpegTranscoder.ParseProbe(json);

        Assert.Equal("h264", probe.VideoCodec);
        Assert.Equal("aac", probe.AudioCodec);
        Assert.Equal(1920, probe.Width);
        Assert.Equal(1080, probe.Height);
        Assert.Equal(5781.733, probe.DurationSeconds, 3);
        Assert.Equal(8_213_412, probe.BitrateBps);
        Assert.Contains("mp4", probe.Container);
    }

    [Fact]
    public void Bitrate_is_derived_from_size_and_duration_when_ffprobe_does_not_give_it()
    {
        const string json = """
            { "streams": [ { "codec_type": "video", "codec_name": "vp9", "width": 1280, "height": 720 } ],
              "format": { "format_name": "matroska,webm", "duration": "100", "size": "12500000" } }
            """;
        Assert.Equal(1_000_000, FfmpegTranscoder.ParseProbe(json).BitrateBps);
        Assert.Null(FfmpegTranscoder.ParseProbe(json).AudioCodec);
    }

    [Fact]
    public void A_file_without_video_stream_is_rejected() =>
        Assert.Throws<VideoTranscodeException>(() => FfmpegTranscoder.ParseProbe("""{ "streams": [ { "codec_type": "audio", "codec_name": "aac" } ], "format": { "duration": "10" } }"""));
}
