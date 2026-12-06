using Atilen.Application.Squads.GetSquad;
using Atilen.Domain.Players;
using Atilen.Domain.Squads;

namespace Atilen.Application.Tests;

// La huella de la página de la plantilla: la misma mientras no cambie nada de lo que se ve, aunque las filas lleguen en
// otro orden; distinta con cualquier cosa que cambie la página (una ficha, el cuerpo técnico, una lesión, un acta) y al
// cambiar de día (cuerpo técnico vigente y días de baja).
public class SquadStampTests
{
    private static readonly DateOnly Today = new(2026, 12, 6);
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);
    private static readonly SquadStampPlayer Pelayo = new(Guid.NewGuid(), "Pelayo Fernández", Position.Defender, null, "ABC123", SquadPlayerStatus.Active, null);
    private static readonly SquadStampPlayer Nel = new(Guid.NewGuid(), "Nel Suárez", Position.Forward, Guid.NewGuid(), null, SquadPlayerStatus.Active, null);
    private static readonly SquadStampStaff Head = new(Guid.NewGuid(), StaffRole.HeadCoach, null, null);
    private static readonly SquadStampItem Injury = new(Guid.NewGuid(), Now);

    private static SquadStampRow Row(
        IReadOnlyList<SquadStampPlayer>? players = null,
        IReadOnlyList<SquadStampStaff>? staff = null,
        IReadOnlyList<SquadStampItem>? injuries = null,
        SquadStampTally? sheets = null,
        SquadStampTally? official = null,
        SquadVisibility visibility = SquadVisibility.Private,
        int? callUpSize = null) =>
        new(visibility, callUpSize, players ?? [Pelayo, Nel], staff ?? [Head], injuries ?? [Injury], [], [],
            sheets ?? new SquadStampTally(30, Now), official ?? new SquadStampTally(12, Now));

    [Fact]
    public void The_same_page_gives_the_same_stamp_whatever_the_order()
    {
        Assert.Equal(SquadStamp.Of(Row(), Today), SquadStamp.Of(Row(players: [Nel, Pelayo]), Today));
        Assert.Equal(16, SquadStamp.Of(Row(), Today).Length);
    }

    [Fact]
    public void Any_change_on_the_page_changes_the_stamp()
    {
        var before = SquadStamp.Of(Row(), Today);
        string[] changed =
        [
            SquadStamp.Of(Row(players: [Pelayo with { Position = Position.Midfielder }, Nel]), Today),
            SquadStamp.Of(Row(players: [Pelayo with { FullName = "Pelayo Fernández García" }, Nel]), Today),
            SquadStamp.Of(Row(players: [Pelayo with { Status = SquadPlayerStatus.Left, LeftAt = Now }, Nel]), Today),
            SquadStamp.Of(Row(players: [Pelayo with { PlayerId = Guid.NewGuid() }, Nel]), Today),
            SquadStamp.Of(Row(players: [Pelayo with { InviteCode = "XYZ789" }, Nel]), Today),
            SquadStamp.Of(Row(players: [Pelayo]), Today),
            SquadStamp.Of(Row(staff: [Head with { ValidUntil = Today }]), Today),
            SquadStamp.Of(Row(staff: [Head, new SquadStampStaff(Guid.NewGuid(), StaffRole.Physio, null, null)]), Today),
            SquadStamp.Of(Row(injuries: [Injury with { At = Now.AddMinutes(1) }]), Today),
            SquadStamp.Of(Row(injuries: []), Today),
            SquadStamp.Of(Row(sheets: new SquadStampTally(30, Now.AddMinutes(1))), Today),
            SquadStamp.Of(Row(sheets: new SquadStampTally(29, Now)), Today),
            SquadStamp.Of(Row(official: new SquadStampTally(13, Now)), Today),
            SquadStamp.Of(Row(visibility: SquadVisibility.Public), Today),
            SquadStamp.Of(Row(callUpSize: 18), Today),
            SquadStamp.Of(Row(), Today.AddDays(1)),
        ];

        Assert.All(changed, stamp => Assert.NotEqual(before, stamp));
        Assert.Equal(changed.Length, changed.Distinct().Count());
    }
}
