namespace Atilen.Domain.Squads;

// Las lesiones de una plantilla para saber quién estaba de baja un día concreto: un lesionado no entrena ni va
// convocado. Se calcula al leer, así que corregir las fechas de una lesión corrige también lo pasado.
public sealed class InjuryCalendar
{
    private readonly ILookup<Guid, PlayerInjury> _byPlayer;

    public static readonly InjuryCalendar Empty = new([]);

    public InjuryCalendar(IEnumerable<PlayerInjury> injuries) =>
        _byPlayer = injuries.OrderByDescending(i => i.StartedOn).ToLookup(i => i.SquadPlayerId);

    // Sin contar la que se hizo en ese mismo partido o entrenamiento (occasionId): hasta lesionarse, jugó o entrenó.
    public PlayerInjury? On(Guid squadPlayerId, DateOnly day, Guid? occasionId = null) =>
        _byPlayer[squadPlayerId].FirstOrDefault(i => i.CoversDay(day) && (occasionId is null || i.OccasionId != occasionId));

    // La que se hizo en ese partido o entrenamiento.
    public PlayerInjury? At(Guid squadPlayerId, Guid occasionId) => _byPlayer[squadPlayerId].FirstOrDefault(i => i.OccasionId == occasionId);

    public IReadOnlyList<PlayerInjury> Of(Guid squadPlayerId) => _byPlayer[squadPlayerId].ToList();
}
