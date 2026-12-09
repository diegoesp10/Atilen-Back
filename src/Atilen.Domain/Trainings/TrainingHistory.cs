namespace Atilen.Domain.Trainings;

public sealed record TrainingHistory(IReadOnlyList<TrainingSlot> Slots, IReadOnlyList<AttendanceMark> Marks)
{
    public IReadOnlyDictionary<(Guid SessionId, Guid SquadPlayerId), AttendanceStatus> MarksByLine() =>
        Marks.GroupBy(m => (m.SessionId, m.SquadPlayerId)).ToDictionary(g => g.Key, g => g.First().Status);
}
