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

// El técnico que manda una jugada a un jugador, con su nombre de ese momento.
public sealed record HighlightSender(Guid CoachId, string Name);

// Una jugada en la biblioteca de una cuenta: su título, su tipo, quiénes la protagonizan (fichas de la plantilla del vídeo)
// y el recorte que se ve. Es de la cuenta que la guardó: la conserva aunque deje el club o la plantilla, y aunque se borre
// el vídeo del partido. La ve ella y, si es de un jugador, el club del vídeo.
//
// La cubre el club del vídeo (su licencia y su espacio) o la licencia propia del jugador (decidido por Diego el 06-12-2026):
// al cuerpo técnico se las cubre el club; a cada jugador, el club le cubre unas pocas a la vez y, con su licencia individual,
// puede tener más. Cuando el jugador deja el club, las que le cubría pasan a su cuenta: las sigue teniendo y el club deja de
// contarlas.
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

    // Quién se la mandó (solo en las mandadas): su nombre de entonces, que sigue valiendo aunque cambie o deje el equipo, y
    // su cuenta, para cambiarlo por «Técnico dado de baja» si se borra.
    public string? SentByName { get; private set; }
    public Guid? SentByCoachId { get; private set; }

    // El club que la cubre (cuenta en su espacio y, en las de un jugador, en las que le cubre); null si la cubre la licencia
    // del jugador o, después de dejar el club, nadie (la sigue teniendo igual).
    public Guid? CoveredByClubId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyCollection<HighlightPlayer> Players => _players.AsReadOnly();

    private Highlight() { }

    public static Highlight Save(
        Guid clipId, HighlightOwner owner, string title, HighlightKind kind, HighlightOrigin origin,
        IEnumerable<Guid> squadPlayerIds, Guid? coveredByClubId, DateTimeOffset now, HighlightSender? sentBy = null)
    {
        if ((owner.CoachId is null) == (owner.PlayerId is null) || owner.CoachId == Guid.Empty || owner.PlayerId == Guid.Empty)
            throw new DomainException(ErrorCode.HighlightOwnerInvalid);

        // Las del cuerpo técnico son material de trabajo del club: siempre las cubre él.
        if (coveredByClubId == Guid.Empty || (owner.CoachId is not null && coveredByClubId is null))
            throw new DomainException(ErrorCode.HighlightOwnerInvalid);

        if (!Enum.IsDefined(origin))
            throw new DomainException(ErrorCode.HighlightKindInvalid);

        if (origin == HighlightOrigin.Sent && (sentBy is null || sentBy.CoachId == Guid.Empty || string.IsNullOrWhiteSpace(sentBy.Name)))
            throw new DomainException(ErrorCode.CommonRequired, "quién la manda");

        var highlight = new Highlight
        {
            Id = NewId(),
            ClipId = Guard.NotEmpty(clipId, nameof(clipId)),
            OwnerUserId = Guard.NotEmpty(owner.UserId, nameof(owner.UserId)),
            OwnerCoachId = owner.CoachId,
            OwnerPlayerId = owner.PlayerId,
            Origin = origin,
            SentByName = origin == HighlightOrigin.Sent ? Guard.NotEmpty(sentBy!.Name, "quién la manda", MaxSenderNameLength) : null,
            SentByCoachId = origin == HighlightOrigin.Sent ? sentBy!.CoachId : null,
            CoveredByClubId = coveredByClubId,
            CreatedAt = now,
        };
        highlight.Describe(title, kind, now);
        highlight.SetPlayers(squadPlayerIds, now);
        return highlight;
    }

    public bool IsOwnedBy(Guid userId) => OwnerUserId == userId;

    // El jugador ya no está en ese club: la jugada pasa a su cuenta. false si no la cubría ese club.
    public bool ReleaseClubCover(Guid clubId, DateTimeOffset now)
    {
        if (OwnerPlayerId is null || CoveredByClubId != clubId) return false;
        CoveredByClubId = null;
        UpdatedAt = now;
        return true;
    }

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

// Las jugadas de una cuenta: todas las de su biblioteca y cuántas de ellas le cubre un club.
public readonly record struct HighlightCount(int Total, int CoveredByClub);

// Las jugadas que cubre ahora un club: las de sus jugadores y las de su cuerpo técnico.
public readonly record struct HighlightClubCover(int Players, int Staff);

public interface IHighlightStore
{
    Task<Highlight?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Highlight>> GetByOwnerAsync(Guid ownerUserId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Highlight>> GetByClipAsync(Guid clipId, CancellationToken cancellationToken = default);

    // Cuántas tiene cada cuenta y cuántas de ellas le cubre ese club (sin club, 0), sin cargarlas. Las cuentas sin
    // ninguna salen con (0, 0).
    Task<IReadOnlyDictionary<Guid, HighlightCount>> CountAsync(IReadOnlyCollection<Guid> ownerUserIds, Guid? clubId, CancellationToken cancellationToken = default);

    // Cuántas cubre ahora ese club, de sus jugadores y de su cuerpo técnico, sin cargarlas.
    Task<HighlightClubCover> CountCoveredByClubAsync(Guid clubId, CancellationToken cancellationToken = default);

    // Las de un jugador que le cubre un club, para pasarlas a su cuenta cuando lo deja.
    Task<IReadOnlyList<Highlight>> GetCoveredByClubAsync(Guid ownerPlayerId, Guid clubId, CancellationToken cancellationToken = default);

    // Las de jugadores recortadas de vídeos de esos equipos (las que ve el club), sin seguimiento de cambios.
    Task<IReadOnlyList<Highlight>> GetOfPlayersByTeamsAsync(IReadOnlyCollection<Guid> teamIds, CancellationToken cancellationToken = default);
    void Add(Highlight highlight);
    void Remove(Highlight highlight);
}
