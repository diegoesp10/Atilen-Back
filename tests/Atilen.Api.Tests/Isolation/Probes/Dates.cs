using System.Globalization;

namespace Atilen.Api.Tests.Isolation.Probes;

internal static class Dates
{
    public static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    public static string Day(int offset) => Today.AddDays(offset).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    // Un tramo que abarca los partidos y entrenamientos del mundo sembrado.
    public static string Range => $"from={Day(-30)}&to={Day(60)}";

    public static DateTimeOffset At(int days, int hour) =>
        new(Today.AddDays(days).ToDateTime(new TimeOnly(hour, 0)), TimeSpan.Zero);
}
