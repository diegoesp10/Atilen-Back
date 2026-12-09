using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Attendance;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Matches;
using FluentValidation;

namespace Atilen.Application.Attendance;

public sealed record SetBoxOfficeTicketsCommand(Guid MatchId, IReadOnlyList<TicketTypeInput> Tickets) : ICommand<BoxOfficeDto>;

internal sealed class SetBoxOfficeTicketsValidator : AbstractValidator<SetBoxOfficeTicketsCommand>
{
    public SetBoxOfficeTicketsValidator()
    {
        RuleFor(x => x.MatchId).NotEmpty();
        RuleFor(x => x.Tickets).NotNull();
        RuleFor(x => x.Tickets.Count).LessThanOrEqualTo(MatchAttendance.MaxTicketTypes).When(x => x.Tickets is not null).OverridePropertyName("tickets");
        RuleForEach(x => x.Tickets).SetValidator(new TicketTypeInputValidator());
    }
}

// Preparar la taquilla (o cambiarla con ella abierta): los tipos de entrada y sus precios. Solo la cuenta del club. Cerrada,
// lo que haya que cambiar se corrige a mano.
internal sealed class SetBoxOfficeTicketsHandler(
    BoxOfficeAccess access,
    BoxOfficeView view,
    IMatchAttendanceStore attendances,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<SetBoxOfficeTicketsCommand, BoxOfficeDto>
{
    public async Task<BoxOfficeDto> Handle(SetBoxOfficeTicketsCommand command, CancellationToken cancellationToken)
    {
        var target = await access.ResolveAsync(new BoxOfficeKey.OfClub(command.MatchId), cancellationToken);
        if (target.Match.Status == MatchStatus.Cancelled)
            throw new ConflictException(ErrorCode.AttendanceNotMatchDay);
        var attendance = target.Attendance;
        if (attendance is { IsOpen: false, OpenedAt: not null })
            throw new ConflictException(ErrorCode.AttendanceBoxOfficeClosed);

        var now = clock.GetUtcNow();
        if (attendance is null)
        {
            attendance = target.Match.NewAttendance(target.Club.Id, target.TeamId, now);
            attendances.Add(attendance);
        }
        var live = attendance.OpenedAt is null
            ? AttendanceEntryTotals.None
            : (await attendances.EntryTotalsAsync([attendance.Id], null, cancellationToken)).GetValueOrDefault(attendance.Id, AttendanceEntryTotals.None);
        attendance.SetTicketTypes(TicketTypeRules.Drafts(command.Tickets), live.Of, now);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return await view.BuildAsync(target with { Attendance = attendance }, null, cancellationToken);
    }
}
