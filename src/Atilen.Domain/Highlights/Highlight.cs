using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;

namespace Atilen.Domain.Highlights;

public enum HighlightKind
{
    Goal = 1,
    Shot = 2,
    Save = 3,
    Recovery = 4,
    Pass = 5,
    Dribble = 6,
    Defense = 7,
    Other = 8,
}

// Cómo llegó a la biblioteca: cortada a mano viendo el vídeo, guardada desde una acción del Ojeador o mandada por el
// cuerpo técnico a un jugador.
public enum HighlightOrigin
{
    Manual = 1,
    Ojeador = 2,
    Sent = 3,
}

// La cuenta dueña de una jugada: un técnico o un jugador (el club no tiene biblioteca de jugadas).
public readonly record struct HighlightOwner(Guid UserId, Guid? CoachId, Guid? PlayerId)
{
    public static HighlightOwner Coach(Guid userId, Guid coachId) => new(userId, coachId, null);

    public static HighlightOwner Player(Guid userId, Guid playerId) => new(userId, null, playerId);
}

// Una jugada en la biblioteca de una cuenta: su título, su tipo, quiénes la protagonizan (fichas de la plantilla del vídeo)
// y el recorte que se ve. Es de la cuenta que la guardó: la conserva aunque deje el club o la plantilla, y aunque se borre
// el vídeo del partido. Por ahora solo la ve ella.
public sealed class Highlight : AggregateRoot
{
    public const int MaxTitleLength = 100;
    public const int MaxPlayers = 11;
    public const int MaxSenderNameLength = 120;

    private readonly List<HighlightPlayer> _players = [];

    public Guid ClipId { get; private set; }
    public Guid OwnerUserId { get; private set; }
    public Guid? OwnerCoachId { get; private set; }
    public Guid? OwnerPlayerId { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public HighlightKind Kind { get; private set; }
    public HighlightOrigin Origin { get; private set; }

    // Quién se la mandó (solo en las mandadas): su nombre de entonces, que sigue valiendo aunque cambie o deje el equipo.
    public string? SentByName { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyCollection<HighlightPlayer> Players => _players.AsReadOnly();

    private Highlight() { }

    public static Highlight Save(
        Guid clipId, HighlightOwner owner, string title, HighlightKind kind, HighlightOrigin origin,
        IEnumerable<Guid> squadPlayerIds, DateTimeOffset now, string? sentByName = null)
    {
        if ((owner.CoachId is null) == (owner.PlayerId is null) || owner.CoachId == Guid.Empty || owner.PlayerId == Guid.Empty)
            throw new DomainException(ErrorCode.HighlightOwnerInvalid);

        if (!Enum.IsDefined(origin))
            throw new DomainException(ErrorCode.HighlightKindInvalid);

        if (origin == HighlightOrigin.Sent && string.IsNullOrWhiteSpace(sentByName))
            throw new DomainException(ErrorCode.CommonRequired, "quién la manda");

        var highlight = new Highlight
        {
            Id = NewId(),
            ClipId = Guard.NotEmpty(clipId, nameof(clipId)),
            OwnerUserId = Guard.NotEmpty(owner.UserId, nameof(owner.UserId)),
            OwnerCoachId = owner.CoachId,
            OwnerPlayerId = owner.PlayerId,
            Origin = origin,
            SentByName = origin == HighlightOrigin.Sent ? Guard.NotEmpty(sentByName, "quién la manda", MaxSenderNameLength) : null,
            CreatedAt = now,
        };
        highlight.Describe(title, kind, now);
        highlight.SetPlayers(squadPlayerIds, now);
        return highlight;
    }

    public bool IsOwnedBy(Guid userId) => OwnerUserId == userId;

    public void Describe(string title, HighlightKind kind, DateTimeOffset now)
    {
        if (!Enum.IsDefined(kind))
            throw new DomainException(ErrorCode.HighlightKindInvalid);

        Title = Guard.NotEmpty(title, "título", MaxTitleLength);
        Kind = kind;
        UpdatedAt = now;
    }

    public void SetPlayers(IEnumerable<Guid> squadPlayerIds, DateTimeOffset now)
    {
        var ids = squadPlayerIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (ids.Count > MaxPlayers)
            throw new DomainException(ErrorCode.HighlightTooManyPlayers, MaxPlayers);

        _players.RemoveAll(p => !ids.Contains(p.SquadPlayerId));
        foreach (var id in ids.Where(id => _players.All(p => p.SquadPlayerId != id)))
            _players.Add(new HighlightPlayer(id));
        UpdatedAt = now;
    }
}

// Un protagonista de la jugada: una ficha de la plantilla del vídeo. Sin clave ajena a la ficha (si la plantilla se borra,
// la jugada sigue y el nombre deja de salir).
public sealed class HighlightPlayer
{
    public Guid SquadPlayerId { get; private set; }

    private HighlightPlayer() { }

    internal HighlightPlayer(Guid squadPlayerId) => SquadPlayerId = squadPlayerId;
}

public interface IHighlightStore
{
    Task<Highlight?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Highlight>> GetByOwnerAsync(Guid ownerUserId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Highlight>> GetByClipAsync(Guid clipId, CancellationToken cancellationToken = default);
    Task<int> CountByOwnerAsync(Guid ownerUserId, CancellationToken cancellationToken = default);
    Task<bool> AnyForClipAsync(Guid clipId, CancellationToken cancellationToken = default);
    void Add(Highlight highlight);
    void Remove(Highlight highlight);
}
