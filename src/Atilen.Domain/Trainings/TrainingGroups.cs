using Atilen.Domain.Players;

namespace Atilen.Domain.Trainings;

public static class TrainingGroups
{
    private static readonly (Position Position, TrainingGroup Group)[] ByPosition =
    [
        (Position.Goalkeeper, TrainingGroup.Goalkeepers),
        (Position.Defender, TrainingGroup.Defenders),
        (Position.Midfielder, TrainingGroup.Midfielders),
        (Position.Forward, TrainingGroup.Forwards),
    ];

    public static TrainingGroup From(IEnumerable<Position>? positions) =>
        Normalize((positions ?? []).Aggregate(TrainingGroup.None, (groups, p) => groups | ByPosition.FirstOrDefault(x => x.Position == p).Group));

    public static TrainingGroup Normalize(TrainingGroup groups)
    {
        groups &= TrainingGroup.All;
        return groups == TrainingGroup.All ? TrainingGroup.None : groups;
    }

    // Vacío = toda la plantilla.
    public static IReadOnlyList<Position> Positions(TrainingGroup groups) =>
        ByPosition.Where(x => groups.HasFlag(x.Group) && x.Group != TrainingGroup.None).Select(x => x.Position).ToList();
}
