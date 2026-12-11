using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;

namespace Atilen.Domain.Pilot;

public enum PilotRequestStatus
{
    New,
    Contacted,
    Invited,
    Discarded,
}

// Un club que pide probar Atilen desde el formulario público (/piloto) mientras la beta está cerrada. El administrador
// le contesta, la descarta o le crea la invitación con la que da de alta el club.
public sealed class PilotRequest : AggregateRoot
{
    public const int NameMaxLength = 120;
    public const int EmailMaxLength = 254;
    public const int PhoneMaxLength = 30;
    public const int RoleMaxLength = 60;
    public const int TeamsMaxLength = 300;
    public const int MessageMaxLength = 1000;

    public string ClubName { get; private set; } = string.Empty;
    public string ContactName { get; private set; } = string.Empty;
    public string? Role { get; private set; }
    public string Email { get; private set; } = string.Empty;
    public string? Phone { get; private set; }

    // Equipos y categorías que lo usarían, tal como los escribe el club.
    public string? Teams { get; private set; }
    public string? Message { get; private set; }
    public PilotRequestStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    // Último cambio de estado: desde aquí cuenta su plazo de conservación (RetentionPeriods.PilotRequests).
    public DateTimeOffset? HandledAt { get; private set; }
    public Guid? InvitationId { get; private set; }

    private PilotRequest() { }

    public static PilotRequest Submit(
        string clubName, string contactName, string? role, string email, string? phone, string? teams, string? message, DateTimeOffset now) => new()
        {
            Id = NewId(),
            ClubName = Guard.NotEmpty(clubName, "club", NameMaxLength),
            ContactName = Guard.NotEmpty(contactName, "nombre", NameMaxLength),
            Role = Optional(role, "cargo", RoleMaxLength),
            Email = Guard.NotEmpty(email, "email", EmailMaxLength).ToLowerInvariant(),
            Phone = Optional(phone, "teléfono", PhoneMaxLength),
            Teams = Optional(teams, "equipos", TeamsMaxLength),
            Message = Optional(message, "mensaje", MessageMaxLength),
            Status = PilotRequestStatus.New,
            CreatedAt = now,
        };

    public bool IsOpen => Status is PilotRequestStatus.New or PilotRequestStatus.Contacted;

    // Contactado, descartado o de vuelta a nueva. Invitada solo con su invitación (Invited) y entonces ya no cambia.
    public void ChangeStatus(PilotRequestStatus status, DateTimeOffset now)
    {
        if (Status == PilotRequestStatus.Invited) throw new DomainException(ErrorCode.PilotRequestAlreadyInvited);
        if (status == PilotRequestStatus.Invited) throw new DomainException(ErrorCode.PilotRequestInviteWithTeam);
        if (Status == status) return;
        Status = status;
        HandledAt = now;
    }

    public void Invited(Guid invitationId, DateTimeOffset now)
    {
        if (Status == PilotRequestStatus.Invited) throw new DomainException(ErrorCode.PilotRequestAlreadyInvited);
        Status = PilotRequestStatus.Invited;
        InvitationId = invitationId;
        HandledAt = now;
    }

    private static string? Optional(string? value, string name, int maxLength) =>
        string.IsNullOrWhiteSpace(value) ? null : Guard.NotEmpty(value, name, maxLength);
}

public interface IPilotRequestStore
{
    Task<PilotRequest?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PilotRequest>> GetAllAsync(CancellationToken cancellationToken = default);

    // Una abierta (nueva o contactada) del mismo email desde la fecha: la misma persona que lo vuelve a mandar.
    Task<bool> HasOpenSinceAsync(string email, DateTimeOffset since, CancellationToken cancellationToken = default);
    void Add(PilotRequest request);

    // Las que llevan sin cambiar desde antes de la fecha (su plazo de conservación). Devuelve cuántas.
    Task<int> PurgeBeforeAsync(DateTimeOffset before, CancellationToken cancellationToken = default);
}
