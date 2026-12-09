using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Matches;
using Atilen.Domain.Moderation;
using Atilen.Domain.Referees;
using Atilen.Domain.Teams;

namespace Atilen.Application.Moderation;

public sealed record SetRefereeCommentHiddenCommand(Guid RatingId, bool Hidden) : ICommand<RefereeCommentAdminDto>;

internal sealed class SetRefereeCommentHiddenHandler(
    ICurrentUser currentUser,
    IRefereeStore referees,
    IMatchStore matches,
    ITeamStore teams,
    IForbiddenWordStore words,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<SetRefereeCommentHiddenCommand, RefereeCommentAdminDto>
{
    public async Task<RefereeCommentAdminDto> Handle(SetRefereeCommentHiddenCommand command, CancellationToken cancellationToken)
    {
        var rating = await referees.GetRatingByIdAsync(command.RatingId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.RefereeRatingNotFound, command.RatingId);
        if (command.Hidden) rating.HideComment(currentUser.UserId, clock.GetUtcNow());
        else rating.ShowComment();
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var rows = await RefereeCommentRows.BuildAsync([rating], referees, matches, teams, await words.GetTermsAsync(cancellationToken), cancellationToken);
        return rows[0];
    }
}
