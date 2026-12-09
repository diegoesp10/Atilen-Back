using Atilen.Domain.Attendance;

namespace Atilen.Application.Attendance;

internal static class TicketTypeRules
{
    public static IReadOnlyList<TicketTypeDraft> Drafts(IReadOnlyList<TicketTypeInput> tickets) =>
        tickets.Select(t => new TicketTypeDraft(t.Name, t.PriceCents, t.Id)).ToList();
}
