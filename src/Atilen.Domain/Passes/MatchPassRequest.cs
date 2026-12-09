using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;

namespace Atilen.Domain.Passes;

// Solicitud de acceso a lo interno de un partido: la hace cualquier cuenta de la app sobre una plantilla que abre sus
// actas a solicitudes, y la decide el club propietario (al aprobarla genera el pase para esa persona).
public sealed class MatchPassRequest : AggregateRoot
{
    public Guid SquadId { get; private set; }
    public Guid TeamId { get; private set; }
    public Guid MatchId { get; private set; }
    public Guid ClubId { get; private set; }
    public Guid RequesterUserId { get; private set; }
    public string RequesterName { get; private set; } = string.Empty;
    public bool WantsSheet { get; private set; }
    public bool WantsVideo { get; private set; }
    public string? Message { get; private set; }
    public MatchPassRequestStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? DecidedAt { get; private set; }
    public Guid? PassId { get; private set; }

    public bool IsPending => Status == MatchPassRequestStatus.Pending;

    private MatchPassRequest() { }

    public static MatchPassRequest Create(
        Guid squadId, Guid teamId, Guid matchId, Guid clubId, Guid requesterUserId, string requesterName,
        bool wantsSheet, bool wantsVideo, string? message, DateTimeOffset now)
    {
        if (!wantsSheet && !wantsVideo)
            throw new DomainException(ErrorCode.PassEmpty);

        return new MatchPassRequest
        {
            Id = NewId(),
            SquadId = Guard.NotEmpty(squadId, nameof(squadId)),
            TeamId = Guard.NotEmpty(teamId, nameof(teamId)),
            MatchId = Guard.NotEmpty(matchId, nameof(matchId)),
            ClubId = Guard.NotEmpty(clubId, nameof(clubId)),
            RequesterUserId = Guard.NotEmpty(requesterUserId, nameof(requesterUserId)),
            RequesterName = Guard.NotEmpty(requesterName, "nombre", 150),
            WantsSheet = wantsSheet,
            WantsVideo = wantsVideo,
            Message = string.IsNullOrWhiteSpace(message) ? null : Guard.NotEmpty(message, "mensaje", 300),
            Status = MatchPassRequestStatus.Pending,
            CreatedAt = now,
        };
    }

    public void Approve(Guid passId, DateTimeOffset now)
    {
        EnsurePending();
        PassId = Guard.NotEmpty(passId, nameof(passId));
        Status = MatchPassRequestStatus.Approved;
        DecidedAt = now;
    }

    public void Reject(DateTimeOffset now)
    {
        EnsurePending();
        Status = MatchPassRequestStatus.Rejected;
        DecidedAt = now;
    }

    public void Cancel(DateTimeOffset now)
    {
        EnsurePending();
        Status = MatchPassRequestStatus.Cancelled;
        DecidedAt = now;
    }

    private void EnsurePending()
    {
        if (!IsPending)
            throw new DomainException(ErrorCode.PassRequestClosed);
    }
}
