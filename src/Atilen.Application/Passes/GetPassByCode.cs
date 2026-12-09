using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Matches;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Matches;
using Atilen.Domain.Passes;
using Atilen.Domain.Teams;
using FluentValidation;

namespace Atilen.Application.Passes;

public sealed record GetPassByCodeQuery(string Code) : IQuery<PassPreviewDto>;

internal sealed class GetPassByCodeValidator : AbstractValidator<GetPassByCodeQuery>
{
    public GetPassByCodeValidator() => RuleFor(x => x.Code).NotEmpty().MaximumLength(30);
}

internal sealed class GetPassByCodeHandler(
    ICurrentUser currentUser,
    IMatchPassStore passes,
    IMatchStore matches,
    ITeamStore teams,
    IClubStore clubs,
    ICoachStore coaches,
    IClubPayoutAccountStore accounts,
    TimeProvider clock) : IQueryHandler<GetPassByCodeQuery, PassPreviewDto>
{
    public async Task<PassPreviewDto> Handle(GetPassByCodeQuery query, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId) throw new UnauthenticatedException();

        var pass = await passes.GetByCodeAsync(query.Code, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.PassNotFound);
        var match = await matches.GetByIdAsync(pass.MatchId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.MatchNotFound, pass.MatchId);
        var teamMap = await PassContext.TeamsOfAsync([match], teams, cancellationToken);
        var club = await clubs.GetByIdAsync(pass.ClubId, cancellationToken);

        var mine = pass.RedeemedByUserId == userId;
        var someoneElse = (pass.IsRedeemed && !mine) || (pass.ForUserId is { } intended && intended != userId);

        // Quién se lo mandó, como en «Por canjear», solo a la cuenta a la que se lo mandaron: a cualquier otra que abra
        // el enlace no se le dice qué técnico reparte pases ni a quién.
        string? sentByCoach = null;
        if (pass.ForUserId == userId && pass.RequestId is null && pass.CreatedByCoachId is { } coachId)
            sentByCoach = (await coaches.GetByIdAsync(coachId, cancellationToken))?.DisplayName ?? "Técnico";

        return new PassPreviewDto(
            pass.Code, pass.StatusOn(clock.GetUtcNow()), pass.SquadId, pass.TeamId, teamMap.GetValueOrDefault(pass.TeamId)?.Name ?? "Equipo",
            club?.Name ?? "Club", MatchMapper.ToDto(match, teamMap), pass.IncludesSheet, pass.IncludesVideo, pass.AllowsDownload,
            pass.PriceCents, pass.Currency, pass.ExpiresAt, mine, someoneElse, await PassSelling.CanChargeAsync(pass.ClubId, accounts, cancellationToken),
            sentByCoach);
    }
}
