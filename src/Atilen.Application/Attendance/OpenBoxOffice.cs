using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Attendance;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using FluentValidation;

namespace Atilen.Application.Attendance;

public sealed record OpenBoxOfficeCommand(BoxOfficeKey Key, IReadOnlyList<TicketTypeInput>? Tickets, Guid? DeviceId) : ICommand<BoxOfficeDto>;

internal sealed class OpenBoxOfficeValidator : AbstractValidator<OpenBoxOfficeCommand>
{
    public OpenBoxOfficeValidator()
    {
        RuleFor(x => x.Tickets!.Count).LessThanOrEqualTo(MatchAttendance.MaxTicketTypes).When(x => x.Tickets is not null).OverridePropertyName("tickets");
        RuleForEach(x => x.Tickets).SetValidator(new TicketTypeInputValidator());
    }
}

// Iniciar la recaudación el día del partido. La cuenta del club puede traer los tipos y precios (lo que prepara en ese
// momento) y volver a abrirla si se cerró antes de tiempo; con el enlace de la puerta se abre con lo que el club preparó y
// solo la primera vez (si alguien la cerró, la vuelve a abrir el club).
internal sealed class OpenBoxOfficeHandler(
    BoxOfficeAccess access,
    BoxOfficeView view,
    IMatchAttendanceStore attendances,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<OpenBoxOfficeCommand, BoxOfficeDto>
{
    public async Task<BoxOfficeDto> Handle(OpenBoxOfficeCommand command, CancellationToken cancellationToken)
    {
        var target = await access.ResolveAsync(command.Key, cancellationToken);
        var now = clock.GetUtcNow();
        if (!MatchAttendance.OpensFor(target.Match.KickoffAt, target.Match.Status, now))
            throw new ConflictException(ErrorCode.AttendanceNotMatchDay);

        var attendance = target.Attendance;
        if (target.ByDoor && attendance is { OpenedAt: not null, IsOpen: false })
            throw new ConflictException(ErrorCode.AttendanceBoxOfficeClosed);
        var wasOpen = attendance?.IsOpen == true;
        if (attendance is null)
        {
            attendance = target.Match.NewAttendance(target.Club.Id, target.TeamId, now);
            attendances.Add(attendance);
        }
        var newTickets = target.ByDoor ? null : command.Tickets;
        if (newTickets is not null)
        {
            var live = attendance.OpenedAt is null
                ? AttendanceEntryTotals.None
                : (await attendances.EntryTotalsAsync([attendance.Id], null, cancellationToken)).GetValueOrDefault(attendance.Id, AttendanceEntryTotals.None);
            attendance.SetTicketTypes(TicketTypeRules.Drafts(newTickets), live.Of, now);
        }
        attendance.Open(now);
        if (!wasOpen || newTickets is not null)
            await unitOfWork.SaveChangesAsync(cancellationToken);

        return await view.BuildAsync(target with { Attendance = attendance }, command.DeviceId, cancellationToken);
    }
}
