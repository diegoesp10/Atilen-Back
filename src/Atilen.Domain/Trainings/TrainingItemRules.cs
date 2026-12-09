using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;

namespace Atilen.Domain.Trainings;

// Los ejercicios de una sesión (de la plantilla o planificada): como mucho MaxItems, cada uno con su tipo, su duración y
// sus notas, y entre todos una duración de sesión válida. Devuelve los borradores limpios y lo que suman (null si no hay).
internal static class TrainingItemRules
{
    public static IReadOnlyList<TrainingItemDraft> Checked(IReadOnlyList<TrainingItemDraft> drafts, out int? plannedMinutes)
    {
        if (drafts.Count > TrainingCatalog.MaxItems)
            throw new DomainException(ErrorCode.TrainingItemsTooMany, TrainingCatalog.MaxItems);

        var items = drafts.Select(Checked).ToList();
        plannedMinutes = items.Count == 0 ? null : items.Sum(i => i.DurationMinutes);
        if (plannedMinutes is < TrainingCatalog.MinDurationMinutes or > TrainingCatalog.MaxDurationMinutes)
            throw new DomainException(ErrorCode.TrainingDurationRange, TrainingCatalog.MinDurationMinutes, TrainingCatalog.MaxDurationMinutes);
        return items;
    }

    private static TrainingItemDraft Checked(TrainingItemDraft draft)
    {
        if (!Enum.IsDefined(draft.Type))
            throw new DomainException(ErrorCode.ExerciseInvalidType);
        if (draft.DurationMinutes is < 1 or > TrainingCatalog.MaxDurationMinutes)
            throw new DomainException(ErrorCode.ExerciseDurationRange, TrainingCatalog.MaxDurationMinutes);

        return draft with
        {
            Name = Guard.NotEmpty(draft.Name, "nombre", 120),
            Notes = string.IsNullOrWhiteSpace(draft.Notes) ? null : Guard.NotEmpty(draft.Notes, "notas", 500),
            Groups = TrainingGroups.Normalize(draft.Groups),
        };
    }
}
