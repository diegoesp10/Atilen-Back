using Atilen.Domain.Common;

namespace Atilen.Domain.Attendance;

public sealed class MatchTicketSale : Entity
{
    public Guid AttendanceId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public int PriceCents { get; private set; }
    // Las vendidas apuntadas a mano (o ya sumadas al corregirla); las de la puerta en directo se suman aparte.
    public int Sold { get; private set; }
    public int Order { get; private set; }

    private MatchTicketSale() { }

    internal static MatchTicketSale Create(Guid attendanceId, string name, int priceCents, int sold, int order)
    {
        var line = new MatchTicketSale { Id = NewId(), AttendanceId = attendanceId };
        line.Change(name, priceCents, sold, order);
        return line;
    }

    internal void Change(string name, int priceCents, int sold, int order)
    {
        Name = Guard.NotEmpty(name, "tipo de entrada", MatchAttendance.MaxTicketNameLength);
        PriceCents = Guard.InRange(priceCents, 0, MatchAttendance.MaxPriceCents, "precio de la entrada");
        Sold = Guard.InRange(sold, 0, MatchAttendance.MaxTicketsPerType, "entradas vendidas");
        Order = order;
    }
}
