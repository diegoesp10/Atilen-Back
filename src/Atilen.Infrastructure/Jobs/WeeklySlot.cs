using System.Globalization;
using Atilen.Infrastructure.FootballData.FutbolAsturiano;

namespace Atilen.Infrastructure.Jobs;

// Un día y una hora fijos de cada semana, en la hora de la federación.
internal sealed record WeeklySlot(DayOfWeek Day, TimeOnly At, TimeZoneInfo Zone)
{
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

    public DateTimeOffset Next(DateTimeOffset after)
    {
        var local = TimeZoneInfo.ConvertTime(after, Zone).DateTime;
        var candidate = local.Date.AddDays(((int)Day - (int)local.DayOfWeek + 7) % 7) + At.ToTimeSpan();
        if (candidate <= local) candidate = candidate.AddDays(7);
        return SiteClock.ToUtc(candidate, Zone);
    }

    public string Describe() => $"Los {Spanish.DateTimeFormat.GetDayName(Day)} a las {At.ToString("H:mm", Spanish)}";
}
