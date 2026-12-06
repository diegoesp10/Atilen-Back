using Atilen.Domain.Squads;

namespace Atilen.Application.Tests;

// Lo que SquadStore.GetStampRowAsync saca con proyecciones, sobre la plantilla en memoria y sus lesiones (sin informes,
// posibles lesiones ni actas): basta para que la huella cambie con las fichas, el cuerpo técnico, los ajustes y las
// lesiones. SquadAccessSqlTests comprueba contra SQL Server que la consulta da lo mismo que las entidades.
internal static class SquadStampStub
{
    public static Task<SquadStampRow?> For(Squad squad, object?[] args, IEnumerable<PlayerInjury>? injuries = null) =>
        Task.FromResult((Guid)args[0]! == squad.Id ? Row(squad, injuries) : null);

    public static SquadStampRow Row(Squad squad, IEnumerable<PlayerInjury>? injuries = null) => new(
        squad.Visibility,
        squad.CallUpSize,
        [.. squad.Players.Select(p => new SquadStampPlayer(p.Id, p.FullName, p.Position, p.PlayerId, p.InviteCode, p.Status, p.LeftAt))],
        [.. squad.Staff.Select(m => new SquadStampStaff(m.CoachId, m.Role, m.LeftAt, m.ValidUntil))],
        [.. (injuries ?? []).Where(i => i.SquadId == squad.Id).Select(i => new SquadStampItem(i.Id, i.UpdatedAt))],
        [],
        [],
        new SquadStampTally(0, null),
        new SquadStampTally(0, null));
}
