namespace Atilen.Domain.Attendance;

// Un tipo de entrada al prepararla o con ella abierta: nombre y precio (las vendidas no se tocan).
public sealed record TicketTypeDraft(string Name, int PriceCents, Guid? Id = null);
