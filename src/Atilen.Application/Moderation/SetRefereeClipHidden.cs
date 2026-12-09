using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Referees;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Matches;
using Atilen.Domain.Moderation;
using Atilen.Domain.Referees;
using Atilen.Domain.Teams;

namespace Atilen.Application.Moderation;

public sealed record SetRefereeClipHiddenCommand(Guid ClipId, bool Hidden) : ICommand<RefereeClipAdminDto>;

internal sealed class SetRefereeClipHiddenHandler(
    ICurrentUser currentUser,
    IRefereeStore referees,
    IMatchStore matches,
    ITeamStore teams,
    RefereeClipCards clipCards,
    IForbiddenWordStore words,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<SetRefereeClipHiddenCommand, RefereeClipAdminDto>
{
    public async Task<RefereeClipAdminDto> Handle(SetRefereeClipHiddenCommand command, CancellationToken cancellationToken)
    {
        var rating = await referees.GetRatingByClipAsync(command.ClipId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.RefereeClipNotFound, command.ClipId);
        if (command.Hidden) rating.HideClip(command.ClipId, currentUser.UserId, clock.GetUtcNow());
        else rating.ShowClip(command.ClipId);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var rows = await RefereeClipRows.BuildAsync([rating], referees, matches, teams, clipCards, await words.GetTermsAsync(cancellationToken), cancellationToken);
        return rows.First(r => r.ClipId == command.ClipId);
    }
}
