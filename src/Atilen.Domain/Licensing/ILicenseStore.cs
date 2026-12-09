namespace Atilen.Domain.Licensing;

public interface ILicenseStore
{
    Task<AccountLicense?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<AccountLicense?> GetByClubAsync(Guid clubId, CancellationToken cancellationToken = default);
    Task<AccountLicense?> GetByPlayerAsync(Guid playerId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AccountLicense>> GetByPlayersAsync(IReadOnlyCollection<Guid> playerIds, CancellationToken cancellationToken = default);
    Task<AccountLicense?> GetByCoachAsync(Guid coachId, CancellationToken cancellationToken = default);
    Task<AccountLicense?> GetBySubscriptionAsync(string subscriptionRef, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AccountLicense>> GetRenewingAsync(string provider, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AccountLicense>> GetAllAsync(CancellationToken cancellationToken = default);
    void Add(AccountLicense license);

    Task<LicensePayment?> GetPaymentBySessionAsync(string sessionId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<LicensePayment>> GetAllPaymentsAsync(CancellationToken cancellationToken = default);
    void AddPayment(LicensePayment payment);
}
