using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;

namespace Atilen.Application.Trainings;

// Los entrenamientos se programan en la hora de los campos asturianos: la repetición semanal mantiene la misma hora
// local aunque cambie el horario de verano.
internal static class TrainingClock
{
    public static readonly TimeZoneInfo Zone = Resolve();

    // Tope de días por consulta del calendario y del listado de entrenamientos (el frontal pide como mucho seis semanas):
    // evita que un intervalo enorme cargue años de sesiones de golpe.
    public const int MaxRangeDays = 120;

    public static void EnsureRange(DateOnly from, DateOnly to)
    {
        if (to.DayNumber - from.DayNumber + 1 > MaxRangeDays)
            throw new DomainException(ErrorCode.CommonOutOfRange, "Días entre from y to", 1, MaxRangeDays);
    }

    private static TimeZoneInfo Resolve()
    {
        foreach (var id in new[] { "Europe/Madrid", "Romance Standard Time" })
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (TimeZoneNotFoundException)
            {
                // Se prueba el siguiente nombre.
            }
            catch (InvalidTimeZoneException)
            {
                // Se prueba el siguiente nombre.
            }
        }
        return TimeZoneInfo.Utc;
    }
}
