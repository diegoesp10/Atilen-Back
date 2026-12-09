using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;

namespace Atilen.Domain.Videos;

public sealed class MatchVideo : AggregateRoot
{
    public const long MinSizeBytes = 1024;
    public const int MaxErrorLength = 1000;
    public const int MaxTitleLength = 150;
    public const int MaxFileNameLength = 255;

    public Guid SquadId { get; private set; }
    public Guid TeamId { get; private set; }
    public Guid MatchId { get; private set; }
    public Guid SeasonId { get; private set; }
    public Guid? UploadedByCoachId { get; private set; }
    public Guid? UploadedByClubId { get; private set; }
    public VideoPart Part { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string FileName { get; private set; } = string.Empty;
    public string ContentType { get; private set; } = string.Empty;
    public long SizeBytes { get; private set; }

    public string StorageKey { get; private set; } = string.Empty;
    public DateTimeOffset UploadedAt { get; private set; }
    public DateTimeOffset? DeletedAt { get; private set; }

    public VideoStatus Status { get; private set; } = VideoStatus.Uploaded;
    public int ProcessingProgress { get; private set; }
    public int ProcessingAttempts { get; private set; }
    public DateTimeOffset? ProcessingStartedAt { get; private set; }
    public DateTimeOffset? ProcessedAt { get; private set; }
    public string? ProcessingError { get; private set; }

    // Lo que ocupaba el archivo subido cuando se ha sustituido por el comprimido.
    public long? OriginalSizeBytes { get; private set; }
    public int? DurationSeconds { get; private set; }
    public int? Height { get; private set; }

    public bool IsDeleted => DeletedAt is not null;

    public bool AwaitsProcessing(int maxAttempts) => !IsDeleted && Status == VideoStatus.Uploaded && ProcessingAttempts < maxAttempts;

    private MatchVideo() { }

    public static MatchVideo Upload(
        Guid squadId, Guid teamId, Guid matchId, Guid seasonId, Guid? coachId, VideoPart part,
        string title, string fileName, string contentType, long sizeBytes, string storageKey, DateTimeOffset now, Guid? clubId = null)
    {
        VideoOwner.EnsureValid(coachId, clubId);
        if (sizeBytes < MinSizeBytes)
            throw new DomainException(ErrorCode.VideoTooSmall);

        if (!Enum.IsDefined(part))
            throw new DomainException(ErrorCode.VideoPartInvalid);

        return new MatchVideo
        {
            Id = NewId(),
            SquadId = Guard.NotEmpty(squadId, nameof(squadId)),
            TeamId = Guard.NotEmpty(teamId, nameof(teamId)),
            MatchId = Guard.NotEmpty(matchId, nameof(matchId)),
            SeasonId = Guard.NotEmpty(seasonId, nameof(seasonId)),
            UploadedByCoachId = coachId,
            UploadedByClubId = clubId,
            Part = part,
            Title = Guard.NotEmpty(title, "título", MaxTitleLength),
            FileName = Guard.NotEmpty(fileName, "archivo", MaxFileNameLength),
            ContentType = Guard.NotEmpty(contentType, "tipo de contenido", 100),
            SizeBytes = sizeBytes,
            StorageKey = Guard.NotEmpty(storageKey, nameof(storageKey), 500),
            UploadedAt = now,
        };
    }

    public void Delete(DateTimeOffset now)
    {
        if (IsDeleted)
            throw new DomainException(ErrorCode.VideoAlreadyDeleted);

        DeletedAt = now;
    }

    // Devuelve si cambió algo: los vídeos subidos antes de nombrarse por el partido se renombran una sola vez.
    public bool Rename(string title, string fileName)
    {
        title = Guard.NotEmpty(title, "título", MaxTitleLength);
        fileName = Guard.NotEmpty(fileName, "archivo", MaxFileNameLength);
        if (Title == title && FileName == fileName) return false;

        Title = title;
        FileName = fileName;
        return true;
    }

    public void StartProcessing(DateTimeOffset now)
    {
        if (IsDeleted || Status != VideoStatus.Uploaded)
            throw new DomainException(ErrorCode.VideoNotPending);

        Status = VideoStatus.Processing;
        ProcessingAttempts++;
        ProcessingStartedAt = now;
        ProcessingProgress = 0;
        ProcessingError = null;
    }

    public void ReportProgress(int percent)
    {
        EnsureProcessing();
        ProcessingProgress = Math.Clamp(percent, 0, 100);
    }

    // El archivo subido ya venía ligero: se queda tal cual.
    public void KeepOriginal(int? durationSeconds, int? height, DateTimeOffset now)
    {
        EnsureProcessing();
        DurationSeconds = durationSeconds;
        Height = height;
        Finish(now);
    }

    // El comprimido sustituye al original (que se borra después): desde ahora se sirve el nuevo archivo.
    public void Compressed(string storageKey, long sizeBytes, string contentType, string fileName, int durationSeconds, int height, DateTimeOffset now)
    {
        EnsureProcessing();
        if (sizeBytes < MinSizeBytes)
            throw new DomainException(ErrorCode.VideoTooSmall);

        OriginalSizeBytes = SizeBytes;
        StorageKey = Guard.NotEmpty(storageKey, nameof(storageKey), 500);
        SizeBytes = sizeBytes;
        ContentType = Guard.NotEmpty(contentType, "tipo de contenido", 100);
        FileName = Guard.NotEmpty(fileName, "archivo", MaxFileNameLength);
        DurationSeconds = durationSeconds;
        Height = height;
        Finish(now);
    }

    public void FailProcessing(string error, DateTimeOffset now)
    {
        EnsureProcessing();
        Status = VideoStatus.Failed;
        ProcessingError = string.IsNullOrWhiteSpace(error) ? "Error desconocido" : error.Length > MaxErrorLength ? error[..MaxErrorLength] : error;
        ProcessedAt = now;
    }

    // El proceso que lo comprimía se paró a medias (apagado, reinicio): vuelve a la cola sin contar el intento.
    public void Requeue()
    {
        if (Status != VideoStatus.Processing) return;
        Status = VideoStatus.Uploaded;
        ProcessingAttempts = Math.Max(0, ProcessingAttempts - 1);
        ProcessingStartedAt = null;
        ProcessingProgress = 0;
    }

    private void Finish(DateTimeOffset now)
    {
        Status = VideoStatus.Ready;
        ProcessingProgress = 100;
        ProcessedAt = now;
        ProcessingError = null;
    }

    private void EnsureProcessing()
    {
        if (Status != VideoStatus.Processing)
            throw new DomainException(ErrorCode.VideoNotProcessing);
    }

    // Un partido se sube entero o en dos partes, nunca mezclado; y cada parte una sola vez por plantilla.
    public static void EnsurePartAvailable(IEnumerable<MatchVideo> squadVideos, VideoPart part)
    {
        var existing = squadVideos.Where(v => !v.IsDeleted).Select(v => v.Part).ToList();
        if (existing.Count == 0) return;

        if (existing.Contains(part))
            throw new DomainException(ErrorCode.VideoPartTaken);

        if (part == VideoPart.Full || existing.Contains(VideoPart.Full))
            throw new DomainException(ErrorCode.VideoPartMix);
    }
}
