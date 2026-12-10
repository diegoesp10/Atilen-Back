using Atilen.Domain.Privacy;
using Atilen.Infrastructure.Persistence;
using Atilen.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Atilen.Infrastructure.Privacy;

internal sealed class AccountDeletionStore(AppDbContext db) : IAccountDeletionStore
{
    public Task<AccountDeletion?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.AccountDeletions.FirstOrDefaultAsync(d => d.Id == id, cancellationToken);

    public Task<AccountDeletion?> GetPendingAsync(Guid userId, CancellationToken cancellationToken = default) =>
        db.AccountDeletions.FirstOrDefaultAsync(d => d.UserId == userId && d.CancelledAt == null && d.CompletedAt == null, cancellationToken);

    public async Task<IReadOnlyList<Guid>> GetDueIdsAsync(DateTimeOffset now, int max, CancellationToken cancellationToken = default) =>
        await db.AccountDeletions.AsNoTracking()
            .Where(d => d.CancelledAt == null && d.CompletedAt == null && d.DueAt <= now)
            .OrderBy(d => d.DueAt)
            .Select(d => d.Id)
            .Take(max)
            .ToListAsync(cancellationToken);

    public Task<int> PurgeSettledBeforeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken = default) =>
        db.AccountDeletions.Where(d => d.CompletedAt < cutoff || d.CancelledAt < cutoff).ExecuteDeleteAsync(cancellationToken);

    public void Add(AccountDeletion deletion) => db.AccountDeletions.Add(deletion);
}

internal sealed class AccountDeletionConfiguration : IEntityTypeConfiguration<AccountDeletion>
{
    public void Configure(EntityTypeBuilder<AccountDeletion> builder)
    {
        builder.ToTable("AccountDeletions", t => t.HasCheckConstraint("CK_AccountDeletions_Profile",
            "([PlayerId] IS NOT NULL AND [CoachId] IS NULL AND [ClubId] IS NULL) OR " +
            "([PlayerId] IS NULL AND [CoachId] IS NOT NULL AND [ClubId] IS NULL) OR " +
            "([PlayerId] IS NULL AND [CoachId] IS NULL AND [ClubId] IS NOT NULL)"));
        builder.ConfigureAggregate();

        // Una cuenta tiene como mucho una baja pendiente; el trabajo de los plazos busca las que ya han cumplido el suyo.
        builder.HasIndex(d => d.UserId).IsUnique().HasFilter("[CancelledAt] IS NULL AND [CompletedAt] IS NULL");
        builder.HasIndex(d => d.DueAt).HasFilter("[CancelledAt] IS NULL AND [CompletedAt] IS NULL");
    }
}
