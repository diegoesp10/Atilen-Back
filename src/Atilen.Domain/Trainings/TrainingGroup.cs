namespace Atilen.Domain.Trainings;

// Quién hace un ejercicio, por líneas del campo. Sin ninguna (o con las cuatro) lo hace toda la plantilla.
[Flags]
public enum TrainingGroup
{
    None = 0,
    Goalkeepers = 1,
    Defenders = 2,
    Midfielders = 4,
    Forwards = 8,
    All = Goalkeepers | Defenders | Midfielders | Forwards,
}
