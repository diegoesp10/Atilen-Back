using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Squads;

namespace Atilen.Domain.Passes;

// Pase de un partido: abre a una persona lo interno que una plantilla tiene de ese partido (el acta interna, el vídeo y,
// si el club lo permite, la descarga del archivo). Lo da el club o su cuerpo técnico, se canjea una sola vez dentro de la
// app y queda ligado a la cuenta que lo canjea; si tiene precio, se paga al canjearlo. Nada interno se publica para todos.
public sealed class MatchPass : AggregateRoot
{
    public const int CodeLength = 12;
    public const int MaxPriceCents = 100_000;

    public Guid SquadId { get; private set; }
    public Guid TeamId { get; private set; }
    public Guid MatchId { get; private set; }

    // El club propietario: cobra su parte de las ventas.
    public Guid ClubId { get; private set; }

    public string Code { get; private set; } = string.Empty;
    public bool IncludesSheet { get; private set; }
    public bool IncludesVideo { get; private set; }
    public bool AllowsDownload { get; private set; }
    public int PriceCents { get; private set; }
    public string Currency { get; private set; } = "EUR";

    // Para quién es, como nota del club («Analista del Llanes»).
    public string? Recipient { get; private set; }

    // Si sale de una solicitud o se mandó a una cuenta, solo puede canjearlo esa cuenta.
    public Guid? ForUserId { get; private set; }
    public Guid? RequestId { get; private set; }

    // Nombre de esa cuenta tal como era al darle el pase, para la lista de quien lo dio.
    public string? ForUserName { get; private set; }

    public Guid? CreatedByCoachId { get; private set; }
    public Guid? CreatedByClubId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    // Hasta cuándo se puede canjear; una vez canjeado, el acceso no caduca.
    public DateTimeOffset ExpiresAt { get; private set; }
    public Guid? RedeemedByUserId { get; private set; }

    // Nombre de la cuenta que lo canjeó, tal como era entonces, para la lista del club.
    public string? RedeemedByName { get; private set; }
    public DateTimeOffset? RedeemedAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }

    public bool IsRedeemed => RedeemedByUserId is not null;
    public bool IsRevoked => RevokedAt is not null;
    public bool IsFree => PriceCents == 0;

    private MatchPass() { }

    public static MatchPass Create(
        Guid squadId, Guid teamId, Guid matchId, Guid clubId, bool includesSheet, bool includesVideo, bool allowsDownload,
        int priceCents, string currency, string? recipient, Guid? createdByCoachId, Guid? createdByClubId,
        DateTimeOffset now, TimeSpan redeemWindow, Guid? forUserId = null, Guid? requestId = null, string? forUserName = null)
    {
        if (!includesSheet && !includesVideo)
            throw new DomainException(ErrorCode.PassEmpty);

        if (allowsDownload && !includesVideo)
            throw new DomainException(ErrorCode.PassDownloadNeedsVideo);

        if ((createdByCoachId is null) == (createdByClubId is null))
            throw new DomainException(ErrorCode.VideoManagerRequired);

        return new MatchPass
        {
            Id = NewId(),
            SquadId = Guard.NotEmpty(squadId, nameof(squadId)),
            TeamId = Guard.NotEmpty(teamId, nameof(teamId)),
            MatchId = Guard.NotEmpty(matchId, nameof(matchId)),
            ClubId = Guard.NotEmpty(clubId, nameof(clubId)),
            Code = InviteCodes.Generate(CodeLength),
            IncludesSheet = includesSheet,
            IncludesVideo = includesVideo,
            AllowsDownload = allowsDownload,
            PriceCents = Guard.InRange(priceCents, 0, MaxPriceCents, "precio"),
            Currency = Guard.NotEmpty(currency, "moneda", 3),
            Recipient = string.IsNullOrWhiteSpace(recipient) ? null : Guard.NotEmpty(recipient, "destinatario", 100),
            ForUserId = forUserId,
            RequestId = requestId,
            ForUserName = forUserId is null || string.IsNullOrWhiteSpace(forUserName) ? null : Guard.NotEmpty(forUserName, "nombre", 150),
            CreatedByCoachId = createdByCoachId,
            CreatedByClubId = createdByClubId,
            CreatedAt = now,
            ExpiresAt = now + redeemWindow,
        };
    }

    public MatchPassStatus StatusOn(DateTimeOffset now) =>
        IsRevoked ? MatchPassStatus.Revoked
        : IsRedeemed ? MatchPassStatus.Redeemed
        : now > ExpiresAt ? MatchPassStatus.Expired
        : MatchPassStatus.Pending;

    public void Redeem(Guid userId, string userName, DateTimeOffset now)
    {
        Guard.NotEmpty(userId, nameof(userId));

        if (IsRevoked)
            throw new DomainException(ErrorCode.PassRevoked);

        if (IsRedeemed)
            throw new DomainException(RedeemedByUserId == userId ? ErrorCode.PassAlreadyYours : ErrorCode.PassAlreadyRedeemed);

        if (now > ExpiresAt)
            throw new DomainException(ErrorCode.PassExpired);

        if (ForUserId is { } intended && intended != userId)
            throw new DomainException(ErrorCode.PassNotForYou);

        RedeemedByUserId = userId;
        RedeemedByName = Guard.NotEmpty(userName, "nombre", 150);
        RedeemedAt = now;
    }

    // Si el cobro falla después de reservar el pase, vuelve a quedar libre para quien lo tenía.
    public void ReleaseRedemption()
    {
        RedeemedByUserId = null;
        RedeemedByName = null;
        RedeemedAt = null;
    }

    // Solo se retira mientras nadie lo ha canjeado: una vez canjeado, aunque fuera gratis, quien lo canjeó conserva el acceso.
    public void Revoke(DateTimeOffset now)
    {
        if (IsRedeemed)
            throw new DomainException(ErrorCode.PassRedeemedCannotRevoke);

        RevokedAt ??= now;
    }

    public bool Grants(Guid userId) => !IsRevoked && RedeemedByUserId == userId;
}
