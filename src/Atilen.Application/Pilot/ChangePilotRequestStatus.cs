using System.ComponentModel;
using Atilen.Application.Abstractions.Alerts;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Admin.Alerts;
using Atilen.Application.Common;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Pilot;
using FluentValidation;

namespace Atilen.Application.Pilot;

public sealed record ChangePilotRequestStatusCommand(
    Guid Id,
    [property: Description("New, Contacted o Discarded (para invitar, POST .../invitation con el equipo).")]
    PilotRequestStatus Status) : ICommand<PilotRequestDto>;

internal sealed class ChangePilotRequestStatusValidator : AbstractValidator<ChangePilotRequestStatusCommand>
{
    public ChangePilotRequestStatusValidator() => RuleFor(x => x.Status).IsInEnum();
}

internal sealed class ChangePilotRequestStatusHandler(IPilotRequestStore requests, IAdminAlerts alerts, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<ChangePilotRequestStatusCommand, PilotRequestDto>
{
    public async Task<PilotRequestDto> Handle(ChangePilotRequestStatusCommand command, CancellationToken cancellationToken)
    {
        var request = await requests.GetByIdAsync(command.Id, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.PilotRequestNotFound, command.Id);
        request.ChangeStatus(command.Status, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        if (!request.IsOpen) await alerts.ResolveAsync(AdminAlertCatalog.PilotKey(request.Id), cancellationToken);
        return PilotRequestMapper.ToDto(request, null);
    }
}
