using Atilen.Domain.Common;

namespace Atilen.Domain.Videos;

// Latido de cada trabajador de análisis en marcha (lo manda por /media/analyzer/heartbeat): así la app sabe si hay alguien
// que atienda la cola o si un análisis se va a quedar «en cola» para siempre.
public sealed class VideoAnalyzerHeartbeat
{
    public const int MaxWorkerIdLength = MatchVideoAnalysis.MaxWorkerIdLength;
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan OnlineWindow = TimeSpan.FromMinutes(2);

    public string WorkerId { get; private set; } = "";
    public DateTimeOffset StartedAt { get; private set; }
    public DateTimeOffset SeenAt { get; private set; }

    private VideoAnalyzerHeartbeat() { }

    public VideoAnalyzerHeartbeat(string workerId, DateTimeOffset startedAt, DateTimeOffset now)
    {
        WorkerId = Guard.NotEmpty(workerId, "analizador", MaxWorkerIdLength);
        StartedAt = startedAt;
        SeenAt = now;
    }

    public static bool IsOnline(DateTimeOffset? lastSeen, DateTimeOffset now) => lastSeen is { } seen && now - seen < OnlineWindow;
}
