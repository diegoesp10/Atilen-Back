using Atilen.Application.Audit;
using Atilen.Domain.Audit;
using Atilen.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Atilen.Infrastructure.Audit;

internal sealed class AuditStore(AppDbContext db) : IAuditStore
{
    public void Add(AuditEntry entry) => db.AuditEntries.Add(entry);

    public Task<int> PurgeExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken = default) =>
        db.AuditEntries.Where(e => e.RetainUntil < now).ExecuteDeleteAsync(cancellationToken);
}

internal sealed class AuditReports(AppDbContext db) : IAuditReports
{
    public async Task<AuditPage> SearchAsync(AuditFilter filter, int skip, int take, CancellationToken cancellationToken)
    {
        var entries = db.AuditEntries.AsNoTracking();
        if (filter.From is { } from) entries = entries.Where(e => e.OccurredAt >= from);
        if (filter.To is { } to) entries = entries.Where(e => e.OccurredAt < to);
        if (filter.Action is { } action) entries = entries.Where(e => e.Action == action);
        if (filter.ActorKind is { } kind) entries = entries.Where(e => e.ActorKind == kind);
        if (filter.ClubId is { } clubId) entries = entries.Where(e => e.ClubId == clubId);
        if (filter.Search is { } search)
        {
            var pattern = $"%{EscapeLike(search)}%";
            entries = entries.Where(e =>
                EF.Functions.Like(e.Summary, pattern, "\\")
                || EF.Functions.Like(e.ActorName, pattern, "\\")
                || (e.Detail != null && EF.Functions.Like(e.Detail, pattern, "\\")));
        }

        var total = await entries.CountAsync(cancellationToken);
        var page = await entries
            .OrderByDescending(e => e.OccurredAt)
            .ThenByDescending(e => e.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);
        return new AuditPage(page, total);
    }

    public async Task<IReadOnlyList<Guid>> ClubIdsAsync(CancellationToken cancellationToken) =>
        await db.AuditEntries.AsNoTracking()
            .Where(e => e.ClubId != null)
            .Select(e => e.ClubId!.Value)
            .Distinct()
            .ToListAsync(cancellationToken);

    private static string EscapeLike(string text) =>
        text.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal)
            .Replace("[", "\\[", StringComparison.Ordinal);
}

internal sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.ToTable("AuditEntries");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).UseIdentityColumn();
        builder.Property(e => e.Action).HasConversion<string>().HasMaxLength(40);
        builder.Property(e => e.ActorKind).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.ActorName).HasMaxLength(AuditEntry.MaxActorName).IsRequired();
        builder.Property(e => e.Summary).HasMaxLength(AuditEntry.MaxSummary).IsRequired();
        builder.Property(e => e.Detail).HasMaxLength(AuditEntry.MaxDetail);

        // El visor va siempre de lo último a lo primero, a veces por club o por acción; el trabajo de los plazos borra
        // por fecha de caducidad.
        builder.HasIndex(e => e.OccurredAt);
        builder.HasIndex(e => new { e.ClubId, e.OccurredAt });
        builder.HasIndex(e => new { e.Action, e.OccurredAt });
        builder.HasIndex(e => e.RetainUntil);
    }
}
