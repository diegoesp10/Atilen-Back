using Atilen.Domain.Common;

namespace Atilen.Domain.Trainings;

public sealed class TrainingItem : Entity
{
    public Guid SessionId { get; private set; }
    public int Order { get; private set; }
    public Guid? ExerciseId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public ExerciseType Type { get; private set; }
    public int DurationMinutes { get; private set; }
    public string? Notes { get; private set; }
    public TrainingGroup Groups { get; private set; }

    private TrainingItem() { }

    // El borrador ya viene comprobado (TrainingItemRules).
    internal static TrainingItem Create(Guid sessionId, int order, TrainingItemDraft draft) => new()
    {
        Id = NewId(),
        SessionId = sessionId,
        Order = order,
        ExerciseId = draft.ExerciseId,
        Name = draft.Name,
        Type = draft.Type,
        DurationMinutes = draft.DurationMinutes,
        Notes = draft.Notes,
        Groups = draft.Groups,
    };
}
