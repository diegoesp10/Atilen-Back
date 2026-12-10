using Atilen.Application.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Performances;
using static Atilen.Application.Tests.ClubSquads.ClubSquadFixture;

namespace Atilen.Application.Tests.ClubSquads;

// Dos personas (o dos móviles) con el acta abierta: quien guarda sobre lo que leyó antes no pisa sin enterarse lo que el
// otro guardó mientras tanto. La carrera entre comprobar y guardar la cubre la base (SheetVersionSqlTests).
public class SheetVersionTests
{
    [Fact]
    public async Task A_line_saved_meanwhile_is_not_overwritten()
    {
        var f = new ClubSquadFixture();
        var player = f.Squad.ActivePlayers.Single();
        var read = await f.Sheet(f.CoachUser).Handle(new(f.Squad.Id, f.Played.Id), default);
        var seen = Assert.Single(read.Entries).Version;
        Assert.Equal(SheetVersion.None, seen);

        // Uno guarda dos goles sobre lo que leyó; el otro, que leyó lo mismo, quiere guardar tres.
        await f.Record(f.CoachUser).Handle(new(f.Squad.Id, f.Played.Id, [Line(player.Id) with { Goals = 2, BaseVersion = seen }]), default);
        var error = await Assert.ThrowsAsync<ConflictException>(() =>
            f.Record(f.CoachUser).Handle(new(f.Squad.Id, f.Played.Id, [Line(player.Id) with { Goals = 3, BaseVersion = seen }]), default));

        Assert.Equal(ErrorCode.SheetChangedMeanwhile, error.Code);
        Assert.Equal("la línea de Pelayo Fernández", Assert.Single(error.Args));
        Assert.Equal(2, Assert.Single(f.Performances).Goals);
        Assert.Equal(1, f.Saves);

        // Con la versión de ahora, sí.
        var again = await f.Sheet(f.CoachUser).Handle(new(f.Squad.Id, f.Played.Id), default);
        var now = Assert.Single(again.Entries).Version;
        Assert.NotEqual(seen, now);
        var saved = await f.Record(f.CoachUser).Handle(new(f.Squad.Id, f.Played.Id, [Line(player.Id) with { Goals = 3, BaseVersion = now }]), default);

        Assert.Equal(3, Assert.Single(f.Performances).Goals);
        Assert.NotEqual(now, Assert.Single(saved.Entries).Version);
    }

    [Fact]
    public async Task Sending_again_what_is_already_saved_is_not_a_conflict()
    {
        var f = new ClubSquadFixture();
        var player = f.Squad.ActivePlayers.Single();
        var line = Line(player.Id) with { Notes = "Muy bien arriba", BaseVersion = SheetVersion.None };

        // Se perdió la respuesta y el móvil lo vuelve a mandar con la versión de antes: ya está guardado, así que vale.
        await f.Record(f.CoachUser).Handle(new(f.Squad.Id, f.Played.Id, [line]), default);
        await f.Record(f.CoachUser).Handle(new(f.Squad.Id, f.Played.Id, [line with { Notes = "  Muy bien arriba " }]), default);

        Assert.Equal("Muy bien arriba", Assert.Single(f.Performances).Notes);
        Assert.Equal(2, f.Saves);
    }

    [Fact]
    public async Task Without_a_version_the_line_is_overwritten_as_before()
    {
        var f = new ClubSquadFixture();
        var player = f.Squad.ActivePlayers.Single();

        await f.Record(f.CoachUser).Handle(new(f.Squad.Id, f.Played.Id, [Line(player.Id) with { Goals = 2 }]), default);
        await f.Record(f.CoachUser).Handle(new(f.Squad.Id, f.Played.Id, [Line(player.Id) with { Goals = 4 }]), default);

        var performance = Assert.Single(f.Performances);
        Assert.Equal(4, performance.Goals);
        Assert.Equal(2, performance.Revision);
    }
}
