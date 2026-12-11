using Atilen.Application.Abstractions.Medical;
using Atilen.Application.Privacy.Retention;
using Atilen.Domain.Audit;
using Atilen.Domain.Privacy;

namespace Atilen.Application.Tests.Privacy;

// El trabajo de los plazos: cada cosa con su plazo (RetentionPeriods) y, al borrar una plantilla, sus documentos después de
// la base. Lo que borra cada consulta en SQL Server, y los vídeos del servicio de vídeo, está en DataRetentionSqlTests.
public class DataRetentionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 3, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task The_daily_pass_purges_each_thing_from_its_own_deadline()
    {
        var cutoffs = new Dictionary<string, DateTimeOffset>();
        Func<string, object?[]?, object?> Record(int erased) => (method, args) =>
        {
            cutoffs[method] = (DateTimeOffset)args![0]!;
            return Task.FromResult(erased);
        };

        var applied = await new ApplyDataRetentionHandler(
            Stub<IAuditStore>(Record(1)), Stub<IAccountDeletionStore>(Record(2)), Stub<ICookieStore>(Record(3)), Stub<IExpiredDataEraser>((method, args) =>
                Record(method == nameof(IExpiredDataEraser.EraseClosedClubsAsync) ? 4 : 5)(method, args)),
            Stub<Atilen.Domain.Pilot.IPilotRequestStore>(Record(6)),
            new FakeTimeProvider(Now)).Handle(new ApplyDataRetentionCommand(), default);

        Assert.Equal(new DataRetentionApplied(1, 2, 3, 4, 5, 6), applied);
        Assert.Equal(Now, cutoffs[nameof(IAuditStore.PurgeExpiredAsync)]);
        Assert.Equal(Now.AddDays(-1827), cutoffs[nameof(IAccountDeletionStore.PurgeSettledBeforeAsync)]);
        Assert.Equal(Now.AddDays(-731), cutoffs[nameof(ICookieStore.PurgeConsentsBeforeAsync)]);
        Assert.Equal(Now.AddDays(-366), cutoffs[nameof(IExpiredDataEraser.EraseClosedClubsAsync)]);
        Assert.Equal(Now.AddDays(-2192), cutoffs[nameof(IExpiredDataEraser.ErasePaymentsAsync)]);
        Assert.Equal(Now.AddDays(-366), cutoffs[nameof(Atilen.Domain.Pilot.IPilotRequestStore.PurgeBeforeAsync)]);
    }

    [Fact]
    public async Task A_purged_squad_takes_its_medical_documents()
    {
        DateTimeOffset? closedBefore = null;
        var deleted = new List<string>();
        var eraser = Stub<IClosedSquadEraser>((_, args) =>
        {
            closedBefore = (DateTimeOffset)args![1]!;
            return Task.FromResult<ClosedSquadFiles?>(new ClosedSquadFiles(["lesiones/roto.pdf", "lesiones/bien.pdf"]));
        });

        // Si el almacén falla con uno, la plantilla ya está borrada: los demás se borran igual.
        Assert.True(await new PurgeClosedSquadHandler(eraser, Documents(deleted, failingKey: "lesiones/roto.pdf"), new FakeTimeProvider(Now))
            .Handle(new PurgeClosedSquadCommand(Guid.NewGuid()), default));

        Assert.Equal(Now - RetentionPeriods.ClosedClub, closedBefore);
        Assert.Equal(["lesiones/bien.pdf"], deleted);
    }

    [Fact]
    public async Task A_squad_the_club_has_reclaimed_or_with_videos_left_waits()
    {
        var deleted = new List<string>();
        var eraser = Stub<IClosedSquadEraser>((_, _) => Task.FromResult<ClosedSquadFiles?>(null));

        Assert.False(await new PurgeClosedSquadHandler(eraser, Documents(deleted), new FakeTimeProvider(Now))
            .Handle(new PurgeClosedSquadCommand(Guid.NewGuid()), default));
        Assert.Empty(deleted);
    }

    private static IInjuryDocumentStorage Documents(List<string> deleted, string? failingKey = null) =>
        Stub<IInjuryDocumentStorage>((method, args) =>
        {
            if (method != nameof(IInjuryDocumentStorage.DeleteAsync)) throw new NotSupportedException(method);
            var key = (string)args![0]!;
            if (key == failingKey) throw new IOException("El almacén no responde");
            deleted.Add(key);
            return Task.CompletedTask;
        });
}
