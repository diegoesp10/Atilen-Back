using Atilen.Application.Audit;
using Atilen.Domain.Audit;
using Atilen.Infrastructure.Audit;
using Atilen.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Atilen.Application.Tests.Audit;

// El registro de actividad en SQL Server: los filtros, la búsqueda literal (un «%» o un «_» no son comodines) y la purga.
public class AuditReportsSqlTests
{
    [LocalSqlFact]
    public async Task The_search_filters_in_sql_and_the_purge_only_removes_what_is_due()
    {
        // Base creada solo para esta prueba; nunca usa ni borra la base de desarrollo.
        var database = $"Atilen_Audit_{Guid.NewGuid():N}";
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(
            $"Server=localhost;Database={database};Integrated Security=True;TrustServerCertificate=True;Connect Timeout=10").Options;
        await using var db = new AppDbContext(options);
        try
        {
            await db.Database.MigrateAsync();
            var now = new DateTimeOffset(2026, 7, 1, 10, 0, 0, TimeSpan.Zero);
            var clubA = Guid.NewGuid();
            var clubB = Guid.NewGuid();
            var club = new AuditActor(AuditActorKind.Club, Guid.NewGuid(), "CD Vallobín");
            var store = new AuditStore(db);
            store.Add(AuditEntry.Record(AuditAction.PassPricesChanged, club, "Vídeo al 100% de descuento", clubA, null, now.AddDays(-800)));
            store.Add(AuditEntry.Record(AuditAction.PassGiven, club, "Pase de acta_interna", clubA, null, now.AddHours(-1)));
            store.Add(AuditEntry.Record(AuditAction.PassGiven, club, "Pase de acta interna", clubB, null, now));
            store.Add(AuditEntry.Record(AuditAction.AccountDeleted, AuditActor.System("Atilen"), "Cuenta borrada", null, null, now.AddDays(-800)));
            await db.SaveChangesAsync();
            var reports = new AuditReports(db);

            // Lo más reciente primero, con el total aunque solo llegue una página.
            var firstPage = await reports.SearchAsync(new AuditFilter(null, null, null, null, null, null), 0, 2, default);
            Assert.Equal(4, firstPage.Total);
            Assert.Equal(["Pase de acta interna", "Pase de acta_interna"], firstPage.Entries.Select(e => e.Summary));

            Assert.Equal(["Pase de acta_interna"], await Summaries(new AuditFilter(null, null, null, null, null, "acta_")));
            Assert.Equal(["Vídeo al 100% de descuento"], await Summaries(new AuditFilter(null, null, null, null, null, "100%")));
            Assert.Equal(["Pase de acta_interna"], await Summaries(new AuditFilter(now.AddDays(-1), now, AuditAction.PassGiven, null, clubA, null)));
            Assert.Equal(["Cuenta borrada"], await Summaries(new AuditFilter(null, null, null, AuditActorKind.System, null, "atilen")));
            Assert.Equal(new[] { clubA, clubB }.Order(), (await reports.ClubIdsAsync(default)).Order());

            // A los 800 días ya pasó el plazo general (2 años), pero no el de las bajas (5).
            Assert.Equal(1, await store.PurgeExpiredAsync(now, default));
            Assert.Equal(3, await db.AuditEntries.CountAsync());
            Assert.Contains(await db.AuditEntries.Select(e => e.Action).ToListAsync(), action => action == AuditAction.AccountDeleted);

            async Task<IEnumerable<string>> Summaries(AuditFilter filter) =>
                (await reports.SearchAsync(filter, 0, 50, default)).Entries.Select(e => e.Summary);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }
}
