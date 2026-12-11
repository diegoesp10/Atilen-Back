using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Pilot;
using Atilen.Domain.Pilot;

namespace Atilen.Repository.Pilot;

// Las solicitudes de piloto: el formulario público y su gestión desde la administración.
public interface IPilotRequestsRepository
{
    Task SubmitAsync(SubmitPilotRequestCommand command, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PilotRequestDto>> ListAsync(CancellationToken cancellationToken = default);

    Task<PilotRequestDto> ChangeStatusAsync(Guid id, PilotRequestStatus status, CancellationToken cancellationToken = default);

    Task<PilotRequestDto> InviteAsync(InvitePilotRequestCommand command, CancellationToken cancellationToken = default);
}

internal sealed class PilotRequestsRepository(
    ICommandHandler<SubmitPilotRequestCommand, bool> submit,
    IQueryHandler<ListPilotRequestsQuery, IReadOnlyList<PilotRequestDto>> list,
    ICommandHandler<ChangePilotRequestStatusCommand, PilotRequestDto> changeStatus,
    ICommandHandler<InvitePilotRequestCommand, PilotRequestDto> invite) : IPilotRequestsRepository
{
    public Task SubmitAsync(SubmitPilotRequestCommand command, CancellationToken cancellationToken = default) =>
        submit.Handle(command, cancellationToken);

    public Task<IReadOnlyList<PilotRequestDto>> ListAsync(CancellationToken cancellationToken = default) =>
        list.Handle(new ListPilotRequestsQuery(), cancellationToken);

    public Task<PilotRequestDto> ChangeStatusAsync(Guid id, PilotRequestStatus status, CancellationToken cancellationToken = default) =>
        changeStatus.Handle(new ChangePilotRequestStatusCommand(id, status), cancellationToken);

    public Task<PilotRequestDto> InviteAsync(InvitePilotRequestCommand command, CancellationToken cancellationToken = default) =>
        invite.Handle(command, cancellationToken);
}
