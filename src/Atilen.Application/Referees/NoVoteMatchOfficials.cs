using System.ComponentModel;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Licensing;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Matches;
using Atilen.Domain.Referees;
using Atilen.Domain.Squads;
using FluentValidation;

namespace Atilen.Application.Referees;

// No votar a nadie del equipo arbitral de un partido: «No votado» para cada uno al que el equipo aún no ha contestado.
public sealed record NoVoteMatchOfficialsCommand(
    Guid MatchId,
    [property: Description("Solo si el club tiene los dos equipos del partido: en nombre de cuál.")]
    Guid? TeamId = null,
    [property: Description("Tiene que ser true: es definitivo.")]
    bool Confirmed = false) : ICommand<MatchOfficialsDto>;

internal sealed class NoVoteMatchOfficialsValidator : AbstractValidator<NoVoteMatchOfficialsCommand>
{
    public NoVoteMatchOfficialsValidator()
    {
        RuleFor(x => x.MatchId).NotEmpty();
        RuleFor(x => x.Confirmed).Equal(true).WithCatalogMessage(ErrorCode.RefereeRatingNotConfirmed);
    }
}

internal sealed class NoVoteMatchOfficialsHandler(
    ICurrentUser currentUser,
    ILicenseGate licenses,
    IMatchStore matches,
    IClubStore clubs,
    ISquadStore squads,
    ICoachStore coaches,
    IRefereeStore referees,
    MatchOfficialsBuilder builder,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<NoVoteMatchOfficialsCommand, MatchOfficialsDto>
{
    public async Task<MatchOfficialsDto> Handle(NoVoteMatchOfficialsCommand command, CancellationToken cancellationToken)
    {
        await RefereeAccess.EnsureRaterAsync(currentUser, licenses, cancellationToken);
        var match = await matches.GetByIdAsync(command.MatchId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.MatchNotFound, command.MatchId);
        var now = clock.GetUtcNow();
        if (!match.IsOver(now)) throw new ConflictException(ErrorCode.RefereeMatchNotOver);

        var teamId = await RefereeAccess.RaterTeamAsync(match, currentUser, clubs, squads, clock, command.TeamId, cancellationToken)
            ?? throw new ForbiddenException(ErrorCode.RefereeTeamNotInMatch);
        var answered = (await referees.GetRatingsByMatchesAsync([match.Id], cancellationToken))
            .Where(r => r.TeamId == teamId).Select(r => r.RefereeId).ToHashSet();
        var open = (await referees.GetOfficialsAsync(match.Id, cancellationToken)).Where(o => !answered.Contains(o.RefereeId)).ToList();
        if (open.Count == 0) throw new ConflictException(ErrorCode.RefereeNothingToVote);

        var rater = await RefereeAccess.RaterAsync(match, teamId, currentUser, clubs, coaches, squads, clock, cancellationToken);
        foreach (var official in open)
            referees.AddRating(RefereeRating.Rate(official, teamId, null, null, rater, now));
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return await builder.BuildAsync(match, teamId, cancellationToken);
    }
}
