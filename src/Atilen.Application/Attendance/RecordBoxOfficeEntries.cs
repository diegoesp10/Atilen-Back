using System.ComponentModel;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Attendance;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using FluentValidation;

namespace Atilen.Application.Attendance;

public enum BoxOfficeOperationKind
{
    Enter,
    Undo,
}

[Description("Un toque en la puerta (Enter: una persona, con ticketId o sin entrada) o un «Deshacer» (Undo: el toque con ese id). At es la hora del móvil.")]
public sealed record BoxOfficeOperationInput(Guid Id, BoxOfficeOperationKind Kind, Guid? TicketId, DateTimeOffset At);

public sealed record RecordBoxOfficeEntriesCommand(BoxOfficeKey Key, Guid DeviceId, IReadOnlyList<BoxOfficeOperationInput> Operations)
    : ICommand<BoxOfficeEntriesResultDto>;

internal sealed class RecordBoxOfficeEntriesValidator : AbstractValidator<RecordBoxOfficeEntriesCommand>
{
    // Lo que puede juntar un móvil en su cola sin cobertura y mandar de una vez.
    public const int MaxOperations = 500;

    public RecordBoxOfficeEntriesValidator()
    {
        RuleFor(x => x.DeviceId).NotEmpty();
        RuleFor(x => x.Operations).NotNull();
        RuleFor(x => x.Operations.Count).InclusiveBetween(1, MaxOperations).When(x => x.Operations is not null).OverridePropertyName("operations");
        RuleForEach(x => x.Operations).ChildRules(operation =>
        {
            operation.RuleFor(o => o.Id).NotEmpty();
            operation.RuleFor(o => o.Kind).IsInEnum();
        });
    }
}

// Los toques de la puerta, de uno en uno o la cola entera de un móvil que se quedó sin cobertura, en orden. Un toque que ya
// estaba (un reintento) no cuenta otra vez; «Deshacer» de uno que no está (no llegó a guardarse o ya se corrigió) no hace
// nada. Lo que no se puede guardar (la taquilla ya cerrada, un tipo de entrada que se quitó) vuelve en Rejected y el resto
// se guarda igual.
internal sealed class RecordBoxOfficeEntriesHandler(
    BoxOfficeAccess access,
    BoxOfficeView view,
    IMatchAttendanceStore attendances,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<RecordBoxOfficeEntriesCommand, BoxOfficeEntriesResultDto>
{
    public async Task<BoxOfficeEntriesResultDto> Handle(RecordBoxOfficeEntriesCommand command, CancellationToken cancellationToken)
    {
        var target = await access.ResolveAsync(command.Key, cancellationToken);
        var attendance = target.Attendance;
        if (attendance?.OpenedAt is null)
            throw new ConflictException(ErrorCode.AttendanceNotOpened);

        var now = clock.GetUtcNow();
        var known = (await attendances.GetEntriesAsync(command.Operations.Select(o => o.Id).Distinct().ToList(), cancellationToken))
            .ToDictionary(e => e.Id);
        var rejected = new List<RejectedOperationDto>();
        var changed = false;
        foreach (var operation in command.Operations)
        {
            // Un móvil con la hora adelantada no puede colar un toque después del cierre.
            var madeAt = operation.At > now ? now : operation.At;
            var entry = known.GetValueOrDefault(operation.Id);
            if (entry is not null && entry.AttendanceId != attendance.Id)
            {
                rejected.Add(new(operation.Id, ErrorCode.AttendanceUnknownEntry));
                continue;
            }
            try
            {
                if (operation.Kind == BoxOfficeOperationKind.Enter)
                {
                    if (entry is not null) continue;
                    var created = attendance.Enter(operation.Id, operation.TicketId, command.DeviceId, madeAt, now);
                    attendances.AddEntry(created);
                    known[created.Id] = created;
                    changed = true;
                }
                else if (entry is { UndoneAt: null })
                {
                    attendance.Undo(entry, madeAt, now);
                    changed = true;
                }
            }
            catch (DomainException e)
            {
                rejected.Add(new(operation.Id, e.Code));
            }
        }
        if (changed)
            await unitOfWork.SaveChangesAsync(cancellationToken);

        return new BoxOfficeEntriesResultDto(await view.BuildAsync(target, command.DeviceId, cancellationToken), rejected);
    }
}
