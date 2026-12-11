using System.ComponentModel;
using Atilen.Application.Abstractions.Alerts;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Admin.Alerts;
using Atilen.Application.Clubs.Invitations;
using Atilen.Application.Common;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Pilot;
using FluentValidation;

namespace Atilen.Application.Pilot;

public sealed record InvitePilotRequestCommand(
    Guid Id,
    [property: Description("Un equipo del club (teamId del buscador GET /api/admin/club-invitations/clubs).")]
    Guid TeamId,
    [property: Description("Días que dura la invitación; sin valor, no caduca.")]
    int? ExpiresInDays) : ICommand<PilotRequestDto>;

internal sealed class InvitePilotRequestValidator : AbstractValidator<InvitePilotRequestCommand>
{
    public InvitePilotRequestValidator()
    {
        RuleFor(x => x.TeamId).NotEmpty().WithMessage("Elige el club de la lista.");
        RuleFor(x => x.ExpiresInDays).InclusiveBetween(1, 365).When(x => x.ExpiresInDays.HasValue);
    }
}

// La invitación es la de siempre (mismas comprobaciones: el club no puede tener ya cuenta), con el nombre del club de la
// solicitud como nota; la solicitud queda invitada con ella.
internal sealed class InvitePilotRequestHandler(
    IPilotRequestStore requests,
    ICommandHandler<CreateClubInvitationCommand, ClubInvitationDto> createInvitation,
    IAdminAlerts alerts,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<InvitePilotRequestCommand, PilotRequestDto>
{
    public async Task<PilotRequestDto> Handle(InvitePilotRequestCommand command, CancellationToken cancellationToken)
    {
        var request = await requests.GetByIdAsync(command.Id, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.PilotRequestNotFound, command.Id);
        if (request.Status == PilotRequestStatus.Invited) throw new ConflictException(ErrorCode.PilotRequestAlreadyInvited);

        var invitation = await createInvitation.Handle(new CreateClubInvitationCommand(request.ClubName, command.ExpiresInDays, command.TeamId), cancellationToken);
        request.Invited(invitation.Id, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await alerts.ResolveAsync(AdminAlertCatalog.PilotKey(request.Id), cancellationToken);
        return PilotRequestMapper.ToDto(request, invitation.Code);
    }
}
