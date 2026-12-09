using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Common;
using Atilen.Application.Licensing;
using Atilen.Application.Teams;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Matches;
using Atilen.Domain.Referees;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using FluentValidation;

namespace Atilen.Application.Referees;

// Los árbitros y sus notas los ve cualquiera, con cuenta o sin ella; puntuar es de los clubes y sus cuerpos técnicos
// con licencia vigente.
internal static class RefereeAccess
{
    public static async Task EnsureRaterAsync(ICurrentUser user, ILicenseGate licenses, CancellationToken cancellationToken)
    {
        if (!user.IsAuthenticated) throw new UnauthenticatedException();
        if (user.AccountType is not (AccountType.Club or AccountType.Coach) || !await licenses.IsViewerLicensedAsync(user, cancellationToken))
            throw new ForbiddenException(ErrorCode.RefereeStaffOnly);
    }

    // El equipo del partido en cuyo nombre puntúa la cuenta: el de su club o el de la plantilla de la que es técnico vigente.
    public static async Task<Guid?> RaterTeamAsync(
        Match match, ICurrentUser user, IClubStore clubs, ISquadStore squads, TimeProvider clock, Guid? preferred, CancellationToken cancellationToken)
    {
        var candidates = new List<Guid>();
        if (user.ClubId is { } clubId && await clubs.GetByIdAsync(clubId, cancellationToken) is { } club)
        {
            candidates.AddRange(new[] { match.HomeTeamId, match.AwayTeamId }.Where(club.Manages));
        }
        else if (user.CoachId is { } coachId)
        {
            var today = SquadAccess.Today(clock);
            foreach (var teamId in new[] { match.HomeTeamId, match.AwayTeamId })
                if (await squads.GetByTeamAndSeasonAsync(teamId, match.SeasonId, cancellationToken) is { } squad && squad.IsStaff(coachId, today))
                    candidates.Add(teamId);
        }
        return preferred is { } p && candidates.Contains(p) ? p : candidates.Count > 0 ? candidates[0] : null;
    }

    // Quién vota, tal como es ahora: el club con su nombre o el técnico con su nombre y su función en la plantilla del equipo.
    public static async Task<RefereeRater> RaterAsync(
        Match match, Guid teamId, ICurrentUser user, IClubStore clubs, ICoachStore coaches, ISquadStore squads, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (user.ClubId is { } clubId)
            return new RefereeRater(clubId, null, user.UserId, (await clubs.GetByIdAsync(clubId, cancellationToken))?.Name ?? "Club");

        var coachId = user.CoachId ?? throw new ForbiddenException(ErrorCode.RefereeStaffOnly);
        var coach = await coaches.GetByIdAsync(coachId, cancellationToken);
        var squad = await squads.GetByTeamAndSeasonAsync(teamId, match.SeasonId, cancellationToken);
        return new RefereeRater(null, coachId, user.UserId, coach?.DisplayName ?? "Técnico", squad?.StaffMemberOf(coachId, SquadAccess.Today(clock))?.Role);
    }

    public static RefereeRaterDto Rater(RefereeRating rating) => new(rating.RaterName, rating.RatedByClubId is not null, rating.RaterStaffRole);

    public static TeamRatingDto TeamRating(RefereeRating rating, IReadOnlyDictionary<Guid, Team> teams, RefereeClipCatalog clips)
    {
        var team = teams.GetValueOrDefault(rating.TeamId);
        return new TeamRatingDto(
            rating.TeamId, team?.Name ?? "Equipo", team?.CrestLink(), rating.Score, rating.NoVote, rating.PublicComment, rating.CommentHidden,
            clips.Of(rating), Rater(rating), rating.CreatedAt);
    }

    // Las notas de un partido, primero la del equipo local.
    public static IReadOnlyList<TeamRatingDto> TeamRatings(
        IEnumerable<RefereeRating> ratings, Match match, IReadOnlyDictionary<Guid, Team> teams, RefereeClipCatalog clips) =>
        ratings.OrderBy(r => r.TeamId == match.HomeTeamId ? 0 : 1).Select(r => TeamRating(r, teams, clips)).ToList();

    // Las medias y los recuentos de notas solo cuentan las notas: un «No votado» no es un cero.
    public static IEnumerable<RefereeRating> Scored(IEnumerable<RefereeRating> ratings) => ratings.Where(r => r.Score is not null);

    public static double? Average(IEnumerable<RefereeRating> ratings)
    {
        var list = Scored(ratings).ToList();
        return list.Count == 0 ? null : Math.Round(list.Average(r => r.Score!.Value), 2);
    }
}
