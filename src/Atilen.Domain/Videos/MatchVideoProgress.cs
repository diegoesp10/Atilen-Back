namespace Atilen.Domain.Videos;

public sealed record MatchVideoProgress(Guid Id, VideoStatus Status, int Progress);
