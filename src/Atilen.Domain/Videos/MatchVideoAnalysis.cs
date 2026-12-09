using System.Text.Json;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;

namespace Atilen.Domain.Videos;

public sealed class MatchVideoAnalysis : AggregateRoot
{
    public const int MaxErrorLength = 1000;
    public const int MaxAssignments = 400;
    public const int MaxWorkerIdLength = 100;
    public const int MaxStageLength = 20;
    public const int MaxLiveLength = 4000;
    public const int MaxLogEntries = 40;
    public const int MaxLogTextLength = 300;
    public const int MaxAnalyzerTextLength = 40;
    public const int MaxStageTimes = 20;
    public const int MaxTimingsLength = 2000;

    // La etapa antes de la primera que cuenta el analizador: bajar el vídeo al equipo del trabajador y arrancar el proceso.
    public const string DownloadStage = "download";

    // Por debajo de esto la propuesta se enseña con un aviso: sin balón a la vista la posesión baila, y sin el campo
    // calibrado no salen ni los tercios ni los eventos de geometría (fueras, tiros, córners).
    public const decimal LowBallFramesPct = 35m;
    public const decimal LowCalibratedFramesPct = 50m;

    // El analizador no pudo leer todos los fotogramas del tramo (archivo dañado o cortado): lo que sale es de menos.
    public const decimal LowReadFramesPct = 95m;

    // El campo del modelo del analizador: con él calibra cuando el club del equipo local no ha apuntado las medidas
    // del suyo.
    public const decimal GenericPitchLengthM = 120m;
    public const decimal GenericPitchWidthM = 70m;

    public Guid VideoId { get; private set; }
    public Guid SquadId { get; private set; }
    public Guid MatchId { get; private set; }

    public VideoAnalysisStatus Status { get; private set; } = VideoAnalysisStatus.Pending;
    public int Progress { get; private set; }
    public int Attempts { get; private set; }
    public string? Error { get; private set; }
    public VideoAnalysisFailureCause? FailureCause { get; private set; }
    public DateTimeOffset RequestedAt { get; private set; }
    public DateTimeOffset? StartedAt { get; private set; }
    public DateTimeOffset? FinishedAt { get; private set; }

    // Quién lo está analizando (equipo:proceso) y cuándo dio señales por última vez: si el proceso muere, el latido
    // caduca y otro analizador (o el mismo al volver) lo devuelve a la cola.
    public string? WorkerId { get; private set; }
    public DateTimeOffset? HeartbeatAt { get; private set; }

    // Lo que está haciendo ahora mismo el analizador: la etapa y el último estado que contó (JSON del servicio de vídeo
    // con el minuto del vídeo, jugadores seguidos, velocidad…), y el registro de lo que ha ido sabiendo.
    public string? Stage { get; private set; }
    public string? LiveJson { get; private set; }
    public DateTimeOffset? LiveAt { get; private set; }
    public string? LogJson { get; private set; }

    // Lo que tardó cada etapa del intento (JSON de VideoAnalysisStageTime) y la etapa en curso: desde cuándo y cuánto
    // llevaba en pausa el intento al empezarla, para no contar las pausas en lo que tarda.
    public string? TimingsJson { get; private set; }
    public DateTimeOffset? StageStartedAt { get; private set; }
    public int StagePausedBefore { get; private set; }

    // Desde cuándo está en pausa y cuánto ha estado parado en total (no cuenta en lo que tarda).
    public DateTimeOffset? PausedAt { get; private set; }
    public int PausedSeconds { get; private set; }

    public string? OutputPath { get; private set; }
    public string? AnalyzerName { get; private set; }
    public string? AnalyzerVersion { get; private set; }
    public string? Weights { get; private set; }
    public string? ProposalJson { get; private set; }
    public int? Frames { get; private set; }
    public decimal? BallFramesPct { get; private set; }
    public decimal? CalibratedFramesPct { get; private set; }
    public int? AnalyzedSeconds { get; private set; }
    public decimal? PitchLengthM { get; private set; }
    public decimal? PitchWidthM { get; private set; }
    public decimal? ReadFramesPct { get; private set; }

    // Lo último que el cuerpo técnico volcó al acta: cuál de los dos equipos detectados es el suyo y a qué ficha
    // corresponde cada jugador seguido (JSON tracklet → ficha), para no repetir la asignación al volver.
    public int? OurTeam { get; private set; }
    public string? AssignmentsJson { get; private set; }
    public DateTimeOffset? AppliedAt { get; private set; }

    public bool IsActive => Status is VideoAnalysisStatus.Pending or VideoAnalysisStatus.Running or VideoAnalysisStatus.Paused;

    // Lo tiene un analizador: analizándose o en pausa a medias (con su proceso esperando).
    public bool IsWorking => Status == VideoAnalysisStatus.Running || (Status == VideoAnalysisStatus.Paused && WorkerId is not null);

    public bool GenericPitch => PitchLengthM == GenericPitchLengthM && PitchWidthM == GenericPitchWidthM;

    // Quién analizó el vídeo, como se enseña: «Ojeador 1.0.0».
    public string? Analyzer => AnalyzerName is null || AnalyzerVersion is null ? null : $"{AnalyzerName} {AnalyzerVersion}";

    public bool LowQuality =>
        Status == VideoAnalysisStatus.Ready
        && (BallFramesPct < LowBallFramesPct || CalibratedFramesPct < LowCalibratedFramesPct || ReadFramesPct < LowReadFramesPct);

    private MatchVideoAnalysis() { }

    // Solo se analiza un vídeo cuyo archivo ya no va a cambiar: comprimido (o dejado tal cual), o con la compresión
    // fallida, que sigue sirviendo el original.
    public static bool CanAnalyze(MatchVideo video) => !video.IsDeleted && video.Status is VideoStatus.Ready or VideoStatus.Failed;

    public static MatchVideoAnalysis Queue(MatchVideo video, DateTimeOffset now)
    {
        EnsureAnalyzable(video);
        return new MatchVideoAnalysis
        {
            Id = NewId(),
            VideoId = video.Id,
            SquadId = video.SquadId,
            MatchId = video.MatchId,
            RequestedAt = now,
        };
    }

    // Volver a analizar: se olvida la propuesta anterior (los jugadores seguidos cambian de número de una pasada a otra).
    public void Restart(MatchVideo video, DateTimeOffset now)
    {
        if (video.Id != VideoId)
            throw new DomainException(ErrorCode.VideoAnalysisNotFound);
        EnsureAnalyzable(video);
        if (IsActive)
            throw new DomainException(ErrorCode.VideoAnalysisAlreadyQueued);

        Status = VideoAnalysisStatus.Pending;
        Progress = 0;
        Attempts = 0;
        Error = null;
        FailureCause = null;
        RequestedAt = now;
        StartedAt = null;
        FinishedAt = null;
        PausedAt = null;
        PausedSeconds = 0;
        ClearLive();
        LogJson = null;
        ResetTimings(null);
        ClearResult();
    }

    public void Start(DateTimeOffset now, string? workerId = null)
    {
        if (Status != VideoAnalysisStatus.Pending)
            throw new DomainException(ErrorCode.VideoAnalysisNotPending);

        Status = VideoAnalysisStatus.Running;
        Attempts++;
        Progress = 0;
        Error = null;
        FailureCause = null;
        StartedAt = now;
        FinishedAt = null;
        WorkerId = string.IsNullOrWhiteSpace(workerId) ? null : workerId.Length > MaxWorkerIdLength ? workerId[..MaxWorkerIdLength] : workerId;
        HeartbeatAt = now;
        PausedAt = null;
        PausedSeconds = 0;
        ClearLive();
        LogJson = null;
        // Hasta que el analizador cuente su primera etapa, el trabajador baja el vídeo y lo arranca.
        ResetTimings(now);
    }

    public void ReportProgress(int percent)
    {
        EnsureWorking();
        Progress = Math.Clamp(percent, 0, 99);
    }

    // El último estado que contó el analizador (etapa y detalle) y su avance. Al cambiar de etapa se apunta lo que tardó la
    // anterior.
    public void ReportLive(int percent, string? stage, string? liveJson, DateTimeOffset now)
    {
        EnsureWorking();
        Progress = Math.Clamp(Math.Max(Progress, percent), 0, 99);
        if (!string.IsNullOrWhiteSpace(stage))
        {
            var next = stage.Length > MaxStageLength ? stage[..MaxStageLength] : stage;
            if (next != Stage)
            {
                CloseStage(now);
                Stage = next;
                StageStartedAt = now;
                StagePausedBefore = PausedSecondsAt(now);
            }
        }
        LiveJson = liveJson is { Length: > 0 and <= MaxLiveLength } ? liveJson : LiveJson;
        LiveAt = now;
    }

    // Lo que tardó cada etapa del último intento, en orden, y la que está en marcha con lo que lleva.
    public IReadOnlyList<VideoAnalysisStageTime> StageTimes(DateTimeOffset now) =>
        CurrentStageTime(now) is { } current ? [.. ClosedStageTimes(), current] : ClosedStageTimes();

    // Una cosa más que se sabe del análisis; se guardan las últimas MaxLogEntries.
    public void AddLog(string text, DateTimeOffset now)
    {
        EnsureWorking();
        var clean = string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (clean.Length == 0) return;
        var entries = Log.ToList();
        entries.Add(new VideoAnalysisLogEntry(now, clean.Length > MaxLogTextLength ? clean[..MaxLogTextLength] : clean));
        LogJson = JsonSerializer.Serialize(entries.TakeLast(MaxLogEntries).ToList(), LogJsonOptions);
    }

    public IReadOnlyList<VideoAnalysisLogEntry> Log
    {
        get
        {
            if (string.IsNullOrWhiteSpace(LogJson)) return [];
            try
            {
                return JsonSerializer.Deserialize<List<VideoAnalysisLogEntry>>(LogJson, LogJsonOptions) ?? [];
            }
            catch (JsonException)
            {
                return [];
            }
        }
    }

    private static readonly JsonSerializerOptions LogJsonOptions = new(JsonSerializerDefaults.Web);

    public void Beat(DateTimeOffset now)
    {
        EnsureWorking();
        HeartbeatAt = now;
    }

    // Parar sin perder nada: lo que está en cola no se empieza y lo que se está analizando espera donde va.
    public void Pause(DateTimeOffset now)
    {
        if (Status is not (VideoAnalysisStatus.Pending or VideoAnalysisStatus.Running))
            throw new DomainException(ErrorCode.VideoAnalysisNotPausable);
        Status = VideoAnalysisStatus.Paused;
        PausedAt = now;
    }

    // Sigue donde se quedó: si lo tenía un analizador, vuelve a analizarse; si no, vuelve a la cola.
    public void Resume(DateTimeOffset now)
    {
        if (Status != VideoAnalysisStatus.Paused)
            throw new DomainException(ErrorCode.VideoAnalysisNotPaused);
        if (PausedAt is { } since && now > since)
            PausedSeconds += (int)Math.Round((now - since).TotalSeconds);
        PausedAt = null;
        Status = WorkerId is null ? VideoAnalysisStatus.Pending : VideoAnalysisStatus.Running;
    }

    // Lleva más de `lease` sin dar señales: el proceso que lo analizaba se cerró, se colgó o perdió la base.
    public bool LeaseExpired(DateTimeOffset now, TimeSpan lease) =>
        IsWorking && (HeartbeatAt ?? StartedAt ?? RequestedAt) < now - lease;

    public void Complete(VideoAnalysisOutcome outcome, DateTimeOffset now)
    {
        EnsureWorking();
        if (string.IsNullOrWhiteSpace(outcome.ProposalJson))
            throw new DomainException(ErrorCode.VideoAnalysisEmptyProposal);

        OutputPath = Guard.NotEmpty(outcome.OutputPath, "carpeta de salida", 500);
        AnalyzerName = Guard.NotEmpty(outcome.AnalyzerName, "nombre del analizador", 40);
        AnalyzerVersion = Guard.NotEmpty(outcome.AnalyzerVersion, "versión del analizador", 40);
        Weights = Guard.NotEmpty(outcome.Weights, "modelos", 500);
        ProposalJson = outcome.ProposalJson;
        Frames = Guard.NotNegative(outcome.Frames, "fotogramas");
        BallFramesPct = Guard.InRange(outcome.BallFramesPct, 0m, 100m, "fotogramas con balón");
        CalibratedFramesPct = Guard.InRange(outcome.CalibratedFramesPct, 0m, 100m, "fotogramas calibrados");
        AnalyzedSeconds = Guard.NotNegative(outcome.AnalyzedSeconds, "segundos analizados");
        PitchLengthM = outcome.PitchLengthM;
        PitchWidthM = outcome.PitchWidthM;
        ReadFramesPct = outcome.ReadFramesPct is { } read ? Guard.InRange(read, 0m, 100m, "fotogramas leídos") : null;
        OurTeam = null;
        AssignmentsJson = null;
        AppliedAt = null;

        CloseStage(now);
        Status = VideoAnalysisStatus.Ready;
        Progress = 100;
        Error = null;
        FailureCause = null;
        FinishedAt = now;
        HeartbeatAt = null;
        EndPause(now);
        ClearLive();
    }

    // Se queda la etapa en la que falló (es la última de sus tiempos) y quién lo intentó, si se sabe.
    public void Fail(VideoAnalysisFailure failure, DateTimeOffset now) => FailAt(failure, now, now);

    // Un fallo pasajero (la base, el disco, la red): vuelve a la cola con el intento contado y el motivo a la vista.
    public void RetryLater(VideoAnalysisFailure failure, DateTimeOffset now)
    {
        EnsureWorking();
        CloseStage(now);
        BackToQueue();
        Error = ErrorText(failure.Error);
        FailureCause = failure.Cause;
    }

    // El proceso que lo analizaba se paró a medias (apagado, reinicio): vuelve a la cola sin contar el intento. Si
    // estaba en pausa, sigue en pausa (empezará de nuevo cuando se reanude).
    public void Requeue()
    {
        if (!IsWorking) return;
        BackToQueue();
        Attempts = Math.Max(0, Attempts - 1);
    }

    // El proceso que lo analizaba murió sin avisar (se cerró la ventana, se colgó el equipo): el intento cuenta, por si
    // es el propio vídeo el que lo tumba, y agotados los intentos queda fallido.
    // La etapa en la que estaba se cierra en su último latido: lo que pasa hasta darlo por perdido no es del análisis.
    public void Recover(int maxAttempts, DateTimeOffset now)
    {
        if (!IsWorking) return;
        var lastSign = HeartbeatAt is { } beat && beat < now ? beat : now;
        if (Attempts >= maxAttempts)
        {
            FailAt(new VideoAnalysisFailure(
                "El analizador se paró a medias (se cerró o dejó de responder) y ya no quedan reintentos: vuelve a pedir el análisis.",
                VideoAnalysisFailureCause.WorkerLost), now, lastSign);
            return;
        }
        CloseStage(lastSign);
        BackToQueue();
        Error = "El analizador anterior se paró a medias: se vuelve a intentar.";
        FailureCause = VideoAnalysisFailureCause.WorkerLost;
    }

    public void Cancel(DateTimeOffset now)
    {
        if (!IsActive)
            throw new DomainException(ErrorCode.VideoAnalysisNotActive);

        CloseStage(now);
        Status = VideoAnalysisStatus.Cancelled;
        Progress = 0;
        Error = null;
        FailureCause = null;
        FinishedAt = now;
        WorkerId = null;
        HeartbeatAt = null;
        EndPause(now);
        ClearLive();
    }

    public void MarkApplied(int ourTeam, string assignmentsJson, DateTimeOffset now)
    {
        if (Status != VideoAnalysisStatus.Ready)
            throw new DomainException(ErrorCode.VideoAnalysisNotReady);
        if (ourTeam is not (0 or 1))
            throw new DomainException(ErrorCode.VideoAnalysisTeamInvalid);

        OurTeam = ourTeam;
        AssignmentsJson = assignmentsJson;
        AppliedAt = now;
    }

    private void FailAt(VideoAnalysisFailure failure, DateTimeOffset now, DateTimeOffset stageEnd)
    {
        EnsureWorking();
        CloseStage(stageEnd);
        Status = VideoAnalysisStatus.Failed;
        Error = ErrorText(failure.Error);
        FailureCause = failure.Cause;
        FinishedAt = now;
        HeartbeatAt = null;
        EndPause(now);
        ClearResult();
        AnalyzerName = AnalyzerText(failure.AnalyzerName);
        AnalyzerVersion = AnalyzerText(failure.AnalyzerVersion);
    }

    private void BackToQueue()
    {
        Status = Status == VideoAnalysisStatus.Paused ? VideoAnalysisStatus.Paused : VideoAnalysisStatus.Pending;
        Progress = 0;
        StartedAt = null;
        WorkerId = null;
        HeartbeatAt = null;
        StageStartedAt = null;
        ClearLive();
    }

    private void ResetTimings(DateTimeOffset? stageStartedAt)
    {
        TimingsJson = null;
        StageStartedAt = stageStartedAt;
        StagePausedBefore = 0;
    }

    // Apunta lo que ha tardado la etapa en curso y la da por terminada. Sin etapa en curso (un análisis empezado antes de
    // que se apuntaran los tiempos, o ya cerrada) no hay nada que apuntar.
    private void CloseStage(DateTimeOffset now)
    {
        if (CurrentStageTime(now) is not { } current) return;
        var times = ClosedStageTimes().Append(current with { Current = false }).TakeLast(MaxStageTimes).ToList();
        var json = JsonSerializer.Serialize(times, TimingsJsonOptions);
        if (json.Length <= MaxTimingsLength) TimingsJson = json;
        StageStartedAt = null;
    }

    private VideoAnalysisStageTime? CurrentStageTime(DateTimeOffset now)
    {
        if (StageStartedAt is not { } since) return null;
        var seconds = (int)Math.Round((now - since).TotalSeconds) - (PausedSecondsAt(now) - StagePausedBefore);
        return new VideoAnalysisStageTime(Stage ?? DownloadStage, Math.Max(0, seconds), Current: true);
    }

    private IReadOnlyList<VideoAnalysisStageTime> ClosedStageTimes()
    {
        if (string.IsNullOrWhiteSpace(TimingsJson)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<VideoAnalysisStageTime>>(TimingsJson, TimingsJsonOptions) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    // Lo que lleva en pausa el intento hasta `now`, contando la pausa en curso.
    private int PausedSecondsAt(DateTimeOffset now) =>
        PausedSeconds + (PausedAt is { } since && now > since ? (int)Math.Round((now - since).TotalSeconds) : 0);

    private static readonly JsonSerializerOptions TimingsJsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault,
    };

    private static string? AnalyzerText(string? text)
    {
        var clean = text?.Trim();
        if (string.IsNullOrEmpty(clean)) return null;
        return clean.Length > MaxAnalyzerTextLength ? clean[..MaxAnalyzerTextLength] : clean;
    }

    private void EndPause(DateTimeOffset now)
    {
        if (PausedAt is { } since && now > since)
            PausedSeconds += (int)Math.Round((now - since).TotalSeconds);
        PausedAt = null;
    }

    private void ClearLive()
    {
        Stage = null;
        LiveJson = null;
        LiveAt = null;
    }

    private static string ErrorText(string error) =>
        string.IsNullOrWhiteSpace(error) ? "Error desconocido" : error.Length > MaxErrorLength ? error[..MaxErrorLength] : error;

    private void ClearResult()
    {
        OutputPath = null;
        AnalyzerName = null;
        AnalyzerVersion = null;
        Weights = null;
        ProposalJson = null;
        Frames = null;
        BallFramesPct = null;
        CalibratedFramesPct = null;
        AnalyzedSeconds = null;
        PitchLengthM = null;
        PitchWidthM = null;
        ReadFramesPct = null;
        OurTeam = null;
        AssignmentsJson = null;
        AppliedAt = null;
    }

    private void EnsureWorking()
    {
        if (!IsWorking)
            throw new DomainException(ErrorCode.VideoAnalysisNotRunning);
    }

    private static void EnsureAnalyzable(MatchVideo video)
    {
        if (video.IsDeleted)
            throw new DomainException(ErrorCode.VideoAlreadyDeleted);
        if (!CanAnalyze(video))
            throw new DomainException(ErrorCode.VideoAnalysisVideoNotReady);
    }
}
