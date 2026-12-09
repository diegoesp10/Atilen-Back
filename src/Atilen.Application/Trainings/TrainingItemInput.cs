using System.ComponentModel;
using Atilen.Application.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Players;
using Atilen.Domain.Trainings;
using FluentValidation;

namespace Atilen.Application.Trainings;

public sealed record TrainingItemInput(
    [property: Description("Ejercicio de la biblioteca del que se copia; null si se escribe suelto.")]
    Guid? ExerciseId,
    string Name,
    ExerciseType Type,
    int DurationMinutes,
    string? Notes,
    [property: Description("Quién lo hace: posiciones (Goalkeeper, Defender, Midfielder, Forward); vacío o null = toda la plantilla.")]
    IReadOnlyList<Position>? Positions = null);

internal sealed class TrainingItemInputValidator : AbstractValidator<TrainingItemInput>
{
    public TrainingItemInputValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.DurationMinutes).InclusiveBetween(1, TrainingCatalog.MaxDurationMinutes).WithCatalogMessage(ErrorCode.ExerciseDurationRange, TrainingCatalog.MaxDurationMinutes);
        RuleFor(x => x.Notes).MaximumLength(500);
        RuleForEach(x => x.Positions).IsInEnum();
    }
}
