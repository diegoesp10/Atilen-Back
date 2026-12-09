namespace Atilen.Domain.Videos;

public sealed record VideoAnalysisStampRow(
    Guid VideoId, VideoStatus VideoStatus, int VideoProgress,
    Guid? AnalysisId, VideoAnalysisStatus? Status, int Progress, int Attempts, DateTimeOffset? RequestedAt, DateTimeOffset? StartedAt,
    DateTimeOffset? FinishedAt, DateTimeOffset? LiveAt, DateTimeOffset? PausedAt, int PausedSeconds, bool Working,
    DateTimeOffset? AppliedAt, int? OurTeam, int LogLength);
