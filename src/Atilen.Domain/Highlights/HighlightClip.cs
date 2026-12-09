using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Videos;

namespace Atilen.Domain.Highlights;

// En cola para recortar, recortándose, listo o fallido (tras agotar los intentos).
public enum HighlightClipStatus
{
    Pending = 1,
    Rendering = 2,
    Ready = 3,
    Failed = 4,
}

// El archivo de una jugada: un tramo del vídeo de un partido recortado en su propio MP4 corto. Mientras se edita, la jugada
// es solo un tramo del vídeo del partido; al guardarla se recorta aquí, así se ve (y más adelante se comparte) sin abrir el
// partido entero y sigue estando aunque se borre el vídeo. Un mismo tramo se recorta una vez aunque lo guarden varias
// cuentas (el entrenador y los jugadores a los que se lo manda): cada una tiene su Highlight apuntando a este. Las jugadas
// que un equipo adjunta a su nota a un árbitro (RefereeRatingClip) son también recortes de estos.
public sealed class HighlightClip : AggregateRoot
{
    public const decimal MinSeconds = 3m;
    public const decimal MaxSeconds = 60m;
    public const int MaxErrorLength = 1000;

    // Lo que se reserva si no se sabe cuánto ocupa el vídeo por segundo (unos 5 Mbit/s, un 1080p comprimido).
    private const long FallbackBytesPerSecond = 625_000;

    public Guid VideoId { get; private set; }
    public Guid SquadId { get; private set; }
    public Guid TeamId { get; private set; }
    public Guid MatchId { get; private set; }

    // Segundos del archivo del vídeo del partido, a la décima (los mismos que los momentos del Ojeador).
    public decimal StartSeconds { get; private set; }
    public decimal EndSeconds { get; private set; }

    public HighlightClipStatus Status { get; private set; } = HighlightClipStatus.Pending;
    public int Attempts { get; private set; }
    public string? Error { get; private set; }
    public string? StorageKey { get; private set; }
    public long SizeBytes { get; private set; }
    public int? Height { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? RenderingStartedAt { get; private set; }
    public DateTimeOffset? RenderedAt { get; private set; }

    public decimal DurationSeconds => EndSeconds - StartSeconds;

    public bool IsReady => Status == HighlightClipStatus.Ready && StorageKey is not null;

    public bool AwaitsRendering(int maxAttempts) => Status == HighlightClipStatus.Pending && Attempts < maxAttempts;

    private HighlightClip() { }

    public static HighlightClip Cut(MatchVideo video, decimal startSeconds, decimal endSeconds, DateTimeOffset now)
    {
        if (video.IsDeleted)
            throw new DomainException(ErrorCode.VideoNotFound, video.Id);

        var (start, end) = Range(startSeconds, endSeconds, video.DurationSeconds);
        return new HighlightClip
        {
            Id = NewId(),
            VideoId = video.Id,
            SquadId = video.SquadId,
            TeamId = video.TeamId,
            MatchId = video.MatchId,
            StartSeconds = start,
            EndSeconds = end,
            CreatedAt = now,
        };
    }

    // Lo que ocupará un tramo antes de recortarlo, por lo que ocupa el vídeo por segundo: para saber si cabe en el espacio
    // del club.
    public static long EstimateBytes(MatchVideo video, decimal seconds) =>
        video.DurationSeconds is > 0 and var total
            ? Math.Max(1, (long)(video.SizeBytes / (decimal)total * seconds))
            : (long)(FallbackBytesPerSecond * seconds);

    // El tramo a la décima, entre MinSeconds y MaxSeconds, dentro del vídeo si se sabe cuánto dura (con un segundo de
    // margen: la duración se guarda en segundos enteros).
    public static (decimal Start, decimal End) Range(decimal startSeconds, decimal endSeconds, int? videoSeconds)
    {
        var start = Math.Round(startSeconds, 1, MidpointRounding.AwayFromZero);
        var end = Math.Round(endSeconds, 1, MidpointRounding.AwayFromZero);
        if (start < 0 || end <= start)
            throw new DomainException(ErrorCode.HighlightRangeInvalid);

        var length = end - start;
        if (length < MinSeconds || length > MaxSeconds)
            throw new DomainException(ErrorCode.HighlightLength, MinSeconds, MaxSeconds);

        if (videoSeconds is { } total && end > total + 1)
            throw new DomainException(ErrorCode.HighlightRangeInvalid);

        return (start, end);
    }

    public void StartRendering(DateTimeOffset now)
    {
        if (Status != HighlightClipStatus.Pending)
            throw new DomainException(ErrorCode.HighlightClipNotPending);

        Status = HighlightClipStatus.Rendering;
        Attempts++;
        RenderingStartedAt = now;
        Error = null;
    }

    public void Rendered(string storageKey, long sizeBytes, int? height, DateTimeOffset now)
    {
        EnsureRendering();
        StorageKey = Guard.NotEmpty(storageKey, nameof(storageKey), 500);
        SizeBytes = sizeBytes > 0 ? sizeBytes : throw new DomainException(ErrorCode.VideoTooSmall);
        Height = height;
        Status = HighlightClipStatus.Ready;
        RenderedAt = now;
        Error = null;
    }

    // Con intentos por delante vuelve a la cola; si no, se queda fallido con el motivo.
    public void Fail(string error, int maxAttempts, DateTimeOffset now)
    {
        EnsureRendering();
        Error = string.IsNullOrWhiteSpace(error) ? "Error desconocido" : error.Length > MaxErrorLength ? error[..MaxErrorLength] : error;
        Status = Attempts < maxAttempts ? HighlightClipStatus.Pending : HighlightClipStatus.Failed;
        RenderedAt = Status == HighlightClipStatus.Failed ? now : null;
    }

    // Alguien vuelve a guardar un tramo que no se pudo preparar: se intenta otra vez desde cero.
    public void Retry()
    {
        if (Status != HighlightClipStatus.Failed) return;
        Status = HighlightClipStatus.Pending;
        Attempts = 0;
        Error = null;
        RenderedAt = null;
    }

    // El vídeo del partido ya no está: no se puede recortar nunca.
    public void Abandon(string error, DateTimeOffset now)
    {
        Error = error;
        Status = HighlightClipStatus.Failed;
        RenderedAt = now;
    }

    // El proceso que lo recortaba se paró a medias (apagado, reinicio): vuelve a la cola sin contar el intento.
    public void Requeue()
    {
        if (Status != HighlightClipStatus.Rendering) return;
        Status = HighlightClipStatus.Pending;
        Attempts = Math.Max(0, Attempts - 1);
        RenderingStartedAt = null;
    }

    private void EnsureRendering()
    {
        if (Status != HighlightClipStatus.Rendering)
            throw new DomainException(ErrorCode.HighlightClipNotRendering);
    }
}

// La imagen de portada de una jugada (un JPEG pequeño): va en la base, como los recortes de los jugadores del análisis, para
// pintar la biblioteca sin pedir un enlace firmado por cada jugada.
public sealed class HighlightPoster
{
    public const int MaxBytes = 512 * 1024;

    public Guid ClipId { get; private set; }
    public byte[] Content { get; private set; } = [];

    private HighlightPoster() { }

    public static HighlightPoster For(Guid clipId, byte[] content)
    {
        if (content.Length == 0 || content.Length > MaxBytes)
            throw new DomainException(ErrorCode.HighlightPosterInvalid);

        return new HighlightPoster { ClipId = Guard.NotEmpty(clipId, nameof(clipId)), Content = content };
    }
}

// Una jugada de la biblioteca de una cuenta que hace contar el recorte en el espacio del club: su nombre, su tipo y si es
// del cuerpo técnico o de un jugador.
public sealed record CountedClipHolder(string Title, HighlightKind Kind, bool OfStaff, DateTimeOffset CreatedAt);

// Un recorte que cuenta en el espacio de su equipo y por qué: las jugadas que lo tienen y que cubre el club, y las notas a
// los árbitros que lo llevan adjunto.
public sealed record CountedClip(HighlightClip Clip, IReadOnlyList<CountedClipHolder> Holders, int RefereeNotes);

public interface IHighlightClipStore
{
    Task<HighlightClip?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<HighlightClip>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default);

    // El mismo tramo del mismo vídeo: se reutiliza en vez de recortarlo otra vez.
    Task<HighlightClip?> FindAsync(Guid videoId, decimal startSeconds, decimal endSeconds, CancellationToken cancellationToken = default);

    // Cola de recortes: el pedido hace más tiempo que siga esperando y no haya agotado los intentos.
    Task<HighlightClip?> GetNextPendingAsync(int maxAttempts, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<HighlightClip>> GetRenderingAsync(CancellationToken cancellationToken = default);

    // Recortes que ya no usa nadie (se borraron todas sus jugadas y no van en ninguna nota a un árbitro), creados antes de
    // olderThan.
    Task<IReadOnlyList<HighlightClip>> GetUnusedAsync(DateTimeOffset olderThan, int take, CancellationToken cancellationToken = default);

    // Si alguna cuenta lo tiene en su biblioteca o va adjunto a una nota a un árbitro: mientras tanto no se borra.
    Task<bool> IsInUseAsync(Guid clipId, CancellationToken cancellationToken = default);

    // Si ya cuenta en el espacio de algún club (ver SizeByTeamAsync): un recorte que vuelve a guardarse no ocupa dos veces.
    Task<bool> CountsForClubAsync(Guid clipId, CancellationToken cancellationToken = default);

    // Lo que ocupan los recortes listos de cada equipo (null = de todos) que tiene alguien a quien se los cubre el club o que
    // van adjuntos a una nota del equipo a un árbitro, sin cargarlos: esos cuentan en el espacio del equipo. Los que solo
    // tienen jugadores con su licencia o que ya dejaron el club, no.
    Task<IReadOnlyDictionary<Guid, long>> SizeByTeamAsync(IReadOnlyCollection<Guid>? teamIds, CancellationToken cancellationToken = default);
    Task<int> CountByTeamsAsync(IReadOnlyCollection<Guid> teamIds, CancellationToken cancellationToken = default);

    // Esos mismos recortes de cada equipo, uno a uno y con quién los tiene: para que el club vea qué ocupa su espacio.
    Task<IReadOnlyList<CountedClip>> GetCountedByTeamsAsync(IReadOnlyCollection<Guid> teamIds, CancellationToken cancellationToken = default);

    // Las claves de todos los archivos de recortes: la revisión del almacén no los da por sobrantes.
    Task<IReadOnlyList<string>> GetStorageKeysAsync(CancellationToken cancellationToken = default);

    Task<HighlightPoster?> GetPosterAsync(Guid clipId, CancellationToken cancellationToken = default);
    void Add(HighlightClip clip);
    void AddPoster(HighlightPoster poster);
    void Remove(HighlightClip clip);
}
