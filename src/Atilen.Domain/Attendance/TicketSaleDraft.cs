namespace Atilen.Domain.Attendance;

// Una línea al apuntarla a mano: Sold null conserva las vendidas de la línea (solo con Id).
public sealed record TicketSaleDraft(string Name, int PriceCents, int? Sold, Guid? Id = null);
