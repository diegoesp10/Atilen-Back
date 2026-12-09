using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;

namespace Atilen.Domain.Videos;

// Subida por trozos: el archivo se recibe en orden y se guarda en un temporal hasta completarlo. Cada trozo recibido
// renueva la caducidad, así un partido entero con una conexión lenta no caduca mientras sigue subiendo.
public sealed class VideoUploadSession : AggregateRoot
{
    public Guid SquadId { get; private set; }
    public Guid MatchId { get; private set; }
    public Guid? CoachId { get; private set; }
    public Guid? ClubId { get; private set; }
    public VideoPart Part { get; private set; }

    // El nombre del archivo en el equipo de quien sube: solo sirve para reanudar la subida con el mismo archivo y para su
    // extensión; el vídeo se llama como el partido.
    public string FileName { get; private set; } = string.Empty;
    public string ContentType { get; private set; } = string.Empty;
    public long SizeBytes { get; private set; }
    public int ChunkSize { get; private set; }
    public long ReceivedBytes { get; private set; }
    public string StorageKey { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }

    public bool IsComplete => ReceivedBytes == SizeBytes;
    public int NextChunk => IsComplete ? TotalChunks : (int)(ReceivedBytes / ChunkSize);
    public int TotalChunks => (int)((SizeBytes + ChunkSize - 1) / ChunkSize);

    private VideoUploadSession() { }

    public static VideoUploadSession Begin(
        Guid squadId, Guid matchId, Guid? coachId, VideoPart part, string fileName, string contentType,
        long sizeBytes, int chunkSize, string storageKey, DateTimeOffset now, TimeSpan lifetime, Guid? clubId = null)
    {
        VideoOwner.EnsureValid(coachId, clubId);
        if (sizeBytes < MatchVideo.MinSizeBytes)
            throw new DomainException(ErrorCode.VideoTooSmall);

        if (!Enum.IsDefined(part))
            throw new DomainException(ErrorCode.VideoPartInvalid);

        return new VideoUploadSession
        {
            Id = NewId(),
            SquadId = Guard.NotEmpty(squadId, nameof(squadId)),
            MatchId = Guard.NotEmpty(matchId, nameof(matchId)),
            CoachId = coachId,
            ClubId = clubId,
            Part = part,
            FileName = Guard.NotEmpty(fileName, "archivo", MatchVideo.MaxFileNameLength),
            ContentType = Guard.NotEmpty(contentType, "tipo de contenido", 100),
            SizeBytes = sizeBytes,
            ChunkSize = Guard.InRange(chunkSize, 1024 * 1024, 256 * 1024 * 1024, "tamaño de trozo"),
            StorageKey = Guard.NotEmpty(storageKey, nameof(storageKey), 500),
            CreatedAt = now,
            UpdatedAt = now,
            ExpiresAt = now + lifetime,
        };
    }

    public bool IsExpired(DateTimeOffset now) => now > ExpiresAt;

    public void EnsureAccepts(int chunkIndex, long length, DateTimeOffset now)
    {
        if (IsExpired(now))
            throw new DomainException(ErrorCode.VideoUploadExpired);

        if (chunkIndex != NextChunk)
            throw new DomainException(ErrorCode.VideoUploadChunkOutOfOrder, NextChunk);

        var expected = Math.Min(ChunkSize, SizeBytes - ReceivedBytes);
        if (length != expected)
            throw new DomainException(ErrorCode.VideoUploadChunkSize, expected);
    }

    public void Received(long length, DateTimeOffset now, TimeSpan lifetime)
    {
        ReceivedBytes += length;
        UpdatedAt = now;
        ExpiresAt = now + lifetime;
    }

    public void EnsureComplete()
    {
        if (!IsComplete)
            throw new DomainException(ErrorCode.VideoUploadIncomplete, SizeBytes - ReceivedBytes);
    }
}
