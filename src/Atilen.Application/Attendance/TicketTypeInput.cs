using System.ComponentModel;
using Atilen.Domain.Attendance;
using FluentValidation;

namespace Atilen.Application.Attendance;

[Description("Un tipo de entrada y su precio en céntimos; con el id de uno que ya estaba se cambia ese (y conserva sus entradas).")]
public sealed record TicketTypeInput(Guid? Id, string Name, int PriceCents);

internal sealed class TicketTypeInputValidator : AbstractValidator<TicketTypeInput>
{
    public TicketTypeInputValidator()
    {
        RuleFor(t => t.Name).NotEmpty().MaximumLength(MatchAttendance.MaxTicketNameLength);
        RuleFor(t => t.PriceCents).InclusiveBetween(0, MatchAttendance.MaxPriceCents);
    }
}
