using Atilen.Domain.Privacy;

namespace Atilen.Domain.Audit;

// Las acciones delicadas que quedan en el registro de actividad. Los números no cambian: se guardan como texto, pero
// el orden de la lista es el de los filtros del visor.
public enum AuditAction
{
    AdminChange = 1,
    AdminSignIn = 2,
    AdminSignInFailed = 3,

    PasswordChanged = 10,
    PasswordReset = 11,
    DataExported = 12,
    DeletionRequested = 13,
    DeletionCancelled = 14,
    AccountDeleted = 15,
    PasskeyAdded = 16,
    PasskeyRemoved = 17,

    LicenseCheckoutStarted = 20,
    LicensePaid = 21,
    LicensePaymentFailed = 22,
    LicenseRenewalChanged = 23,
    LicenseRenewalCancelled = 24,
    LicenseRenewalResumed = 25,
    LicenseAddOnsChanged = 26,

    PassGiven = 30,
    PassRevoked = 31,
    PassRedeemed = 32,
    PassRequestApproved = 33,
    PassRequestRejected = 34,
    PassPricesChanged = 35,
    PayoutRequested = 36,
    PayoutAccountStarted = 37,

    AppointmentCreated = 40,
    AppointmentChanged = 41,
    AppointmentEnded = 42,
    AppointmentRedeemed = 43,
    ClubTeamAdded = 44,
    ClubTeamRemoved = 45,
}

// Quién hizo la acción: una cuenta, el administrador o la propia plataforma (un trabajo programado, la pasarela de pago).
public enum AuditActorKind
{
    System = 1,
    Admin = 2,
    Club = 3,
    Coach = 4,
    Player = 5,
}

public sealed record AuditActor(AuditActorKind Kind, Guid? UserId, string Name)
{
    public static AuditActor System(string name) => new(AuditActorKind.System, null, name);
}

// Una acción delicada: quién, qué, cuándo y, si toca a un club, cuál. Se guarda 2 años; lo de las bajas, 5, con lo que
// queda bloqueado de la cuenta, para poder demostrar que se hizo (política de privacidad, apartado 11).
public sealed class AuditEntry
{
    public const int MaxActorName = 200;
    public const int MaxSummary = 500;
    public const int MaxDetail = 1000;

    public static readonly TimeSpan StandardRetention = RetentionPeriods.ActivityLog;
    public static readonly TimeSpan DeletionRetention = RetentionPeriods.DeletionProof;

    public long Id { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }
    public AuditAction Action { get; private set; }
    public AuditActorKind ActorKind { get; private set; }
    public Guid? ActorUserId { get; private set; }
    public string ActorName { get; private set; } = string.Empty;
    public Guid? ClubId { get; private set; }
    public string Summary { get; private set; } = string.Empty;

    // Lo técnico, para quien investiga (en las del administrador, el método, la ruta y sus valores).
    public string? Detail { get; private set; }
    public DateTimeOffset RetainUntil { get; private set; }

    private AuditEntry() { }

    public static AuditEntry Record(AuditAction action, AuditActor actor, string summary, Guid? clubId, string? detail, DateTimeOffset now) =>
        new()
        {
            OccurredAt = now,
            Action = action,
            ActorKind = actor.Kind,
            ActorUserId = actor.UserId,
            ActorName = Trim(actor.Name, MaxActorName) ?? "Desconocido",
            ClubId = clubId,
            Summary = Trim(summary, MaxSummary) ?? string.Empty,
            Detail = Trim(detail, MaxDetail),
            RetainUntil = now + RetentionOf(action),
        };

    public static TimeSpan RetentionOf(AuditAction action) =>
        action is AuditAction.DeletionRequested or AuditAction.DeletionCancelled or AuditAction.AccountDeleted
            ? DeletionRetention
            : StandardRetention;

    private static string? Trim(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var text = value.Trim();
        return text.Length <= max ? text : string.Concat(text.AsSpan(0, max - 1), "…");
    }
}

public interface IAuditStore
{
    void Add(AuditEntry entry);

    Task<int> PurgeExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken = default);
}
