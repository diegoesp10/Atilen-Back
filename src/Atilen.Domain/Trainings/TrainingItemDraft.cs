namespace Atilen.Domain.Trainings;

// Lo que el cuerpo técnico quiere meter en una sesión: un ejercicio de la biblioteca (con su copia) o uno suelto, y quién
// lo hace (None = toda la plantilla).
public sealed record TrainingItemDraft(Guid? ExerciseId, string Name, ExerciseType Type, int DurationMinutes, string? Notes, TrainingGroup Groups = TrainingGroup.None);
