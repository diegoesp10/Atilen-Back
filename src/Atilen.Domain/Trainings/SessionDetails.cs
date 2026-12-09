using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;

namespace Atilen.Domain.Trainings;

// Lo común de cualquier sesión, la de una plantilla o la planificada por un entrenador: tipo, título (si falta, el del
// tipo), cuándo, cuánto, dónde y notas.
internal sealed record SessionDetails(TrainingKind Kind, string Title, DateTimeOffset StartsAt, int DurationMinutes, string? Location, string? Notes)
{
    public static SessionDetails Checked(TrainingKind kind, string? title, DateTimeOffset startsAt, int durationMinutes, string? location, string? notes)
    {
        if (!Enum.IsDefined(kind))
            throw new DomainException(ErrorCode.TrainingInvalidKind);
        if (durationMinutes is < TrainingCatalog.MinDurationMinutes or > TrainingCatalog.MaxDurationMinutes)
            throw new DomainException(ErrorCode.TrainingDurationRange, TrainingCatalog.MinDurationMinutes, TrainingCatalog.MaxDurationMinutes);

        return new SessionDetails(
            kind,
            string.IsNullOrWhiteSpace(title) ? TrainingCatalog.Info(kind).Label : Guard.NotEmpty(title, "título", 120),
            startsAt,
            durationMinutes,
            string.IsNullOrWhiteSpace(location) ? null : Guard.NotEmpty(location, "lugar", 150),
            string.IsNullOrWhiteSpace(notes) ? null : Guard.NotEmpty(notes, "notas", 2000));
    }
}
