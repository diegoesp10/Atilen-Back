using Atilen.Domain.Alerts;
using Atilen.Domain.Players;
using Atilen.Infrastructure.Alerts;

namespace Atilen.Application.Tests;

public class AlertStampSqlTests
{
    [LocalSqlFact]
    public async Task The_stamp_counts_the_bell_of_one_account_in_a_single_query()
    {
        await using var database = await TestDatabase.CreateAsync("AlertStamp");
        await using var db = database.Context();
        var now = DateTimeOffset.UtcNow;
        var player = Player.Register(Guid.NewGuid(), "Pelayo", Position.Forward, null, now);
        var other = Player.Register(Guid.NewGuid(), "Xuan", Position.Defender, null, now);
        db.AddRange(player, other);
        await db.SaveChangesAsync();
        var store = new AlertStore(db);

        Assert.Equal(new AlertStamp(0, 0, 0, 0), await store.GetStampForAsync(null, player.Id, null));
        Assert.Equal(new AlertStamp(0, 0, 0, 0), await store.GetStampForAsync(null, null, null));

        Alert Raise(Guid playerId, string key) => Alert.ForPlayer(playerId, AlertKind.MatchCallUp, key, "Convocado", "Te han convocado.", null, null, now);
        var seen = Raise(player.Id, "visto");
        var read = Raise(player.Id, "leido");
        var resolved = Raise(player.Id, "resuelto");
        var fresh = Raise(player.Id, "nuevo");
        seen.MarkSeen(now);
        read.MarkRead(now);
        resolved.Resolve(now);
        foreach (var alert in new[] { seen, read, resolved, fresh, Raise(other.Id, "de-otro") }) store.Add(alert);
        await db.SaveChangesAsync();

        // Nuevos: solo el que no se ha visto ni resuelto. Sin leer: todos menos el leído. Vigentes: todos menos el resuelto.
        Assert.Equal(new AlertStamp(4, 1, 3, 3), await store.GetStampForAsync(null, player.Id, null));

        fresh.MarkSeen(now);
        await db.SaveChangesAsync();
        Assert.Equal(new AlertStamp(4, 0, 3, 3), await store.GetStampForAsync(null, player.Id, null));
    }
}
