using Atilen.Application.Abstractions.Videos;

namespace Atilen.Application.Tests.Highlights;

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
