using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;

namespace Atilen.Domain.Privacy;

// «Darme de baja»: la cuenta deja de poder usarse al pedirla y se borra pasados 30 días, salvo que quien la pidió entre
// antes con su contraseña y la cancele. La fila no lleva datos de la persona: queda como constancia de cuándo se pidió y
// cuándo se borró.
public sealed class AccountDeletion : AggregateRoot
{
    public const int GraceDays = 30;

    // Lo que queda a nombre de una cuenta borrada cuando se cumple el plazo de sus compras (en el pase y en el saldo del club).
    public const string ErasedAccountName = "Cuenta borrada";

    public Guid UserId { get; private set; }
    public Guid? PlayerId { get; private set; }
    public Guid? CoachId { get; private set; }
    public Guid? ClubId { get; private set; }
    public DateTimeOffset RequestedAt { get; private set; }
    public DateTimeOffset DueAt { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }

    public bool IsPending => CancelledAt is null && CompletedAt is null;

    public bool IsDue(DateTimeOffset now) => IsPending && DueAt <= now;

    private AccountDeletion() { }

    // Una cuenta es de un solo perfil: jugador, técnico o club.
    public static AccountDeletion Request(Guid userId, Guid? playerId, Guid? coachId, Guid? clubId, DateTimeOffset now)
    {
        if (new[] { playerId, coachId, clubId }.Count(id => id is not null) != 1)
            throw new ArgumentException("La baja es de una cuenta con un solo perfil: jugador, técnico o club.");

        return new AccountDeletion
        {
            Id = NewId(),
            UserId = Guard.NotEmpty(userId, nameof(userId)),
            PlayerId = playerId,
            CoachId = coachId,
            ClubId = clubId,
            RequestedAt = now,
            DueAt = now.AddDays(GraceDays),
        };
    }

    public void Cancel(DateTimeOffset now)
    {
        if (!IsPending) throw new DomainException(ErrorCode.PrivacyNoDeletionPending);
        CancelledAt = now;
    }

    public void Complete(DateTimeOffset now)
    {
        if (!IsDue(now)) throw new InvalidOperationException("La baja no está pendiente o aún no ha cumplido su plazo.");
        CompletedAt = now;
    }
}

public interface IAccountDeletionStore
{
    Task<AccountDeletion?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<AccountDeletion?> GetPendingAsync(Guid userId, CancellationToken cancellationToken = default);

    // Las que ya han cumplido su plazo, de la más antigua a la más reciente.
    Task<IReadOnlyList<Guid>> GetDueIdsAsync(DateTimeOffset now, int max, CancellationToken cancellationToken = default);

    // Borra las cumplidas o canceladas antes de la fecha: lo que acredita la baja ya ha cumplido su plazo.
    Task<int> PurgeSettledBeforeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken = default);

    void Add(AccountDeletion deletion);
}
