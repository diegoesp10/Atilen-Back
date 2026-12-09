using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Licensing;
using Atilen.Application.Matches;
using Atilen.Domain.Clubs;
using Atilen.Domain.Competitions;
using Atilen.Domain.Matches;
using Atilen.Domain.Referees;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using FluentValidation;

namespace Atilen.Application.Referees;

// El equipo arbitral de un partido con sus notas (y sus jugadas), visto por la cuenta que lo pide: si puede puntuar y en
// nombre de qué equipo. preferredTeam: el equipo en cuyo nombre acaba de puntuar.
internal sealed class MatchOfficialsBuilder(
    ICurrentUser user,
    ILicenseGate licenses,
    ITeamStore teams,
    IClubStore clubs,
    ISquadStore squads,
    IRefereeStore referees,
    ICompetitionStore competitions,
    RefereeClipCards clipCards,
    TimeProvider clock)
{
    public async Task<MatchOfficialsDto> BuildAsync(Match match, Guid? preferredTeam, CancellationToken cancellationToken)
    {
        var officials = (await referees.GetOfficialsAsync(match.Id, cancellationToken)).OrderBy(o => o.Role).ToList();
        var people = (await referees.GetByIdsAsync(officials.Select(o => o.RefereeId), cancellationToken)).ToDictionary(r => r.Id);
        var played = match.IsOver(clock.GetUtcNow());
        var raterTeam = await RefereeAccess.RaterTeamAsync(match, user, clubs, squads, clock, preferredTeam, cancellationToken);
        var licensed = raterTeam is not null && await licenses.IsViewerLicensedAsync(user, cancellationToken);
        var here = await referees.GetRatingsByMatchesAsync([match.Id], cancellationToken);
        var clips = await clipCards.ForAsync(here, cancellationToken);
        var teamMap = (await teams.GetByIdsAsync([match.HomeTeamId, match.AwayTeamId], cancellationToken)).ToDictionary(t => t.Id);

        // Media y número de notas de cada árbitro en su función: una consulta agrupada para todo el equipo arbitral.
        var totals = (await referees.GetScoreTotalsAsync(officials.Select(o => o.RefereeId), cancellationToken))
            .GroupBy(t => (t.RefereeId, Duty: t.Role.Duty()))
            .ToDictionary(g => g.Key, g => (Count: g.Sum(t => t.Count), Sum: g.Sum(t => t.Sum)));

        var result = new List<MatchOfficialDto>();
        foreach (var official in officials)
        {
            var (count, sum) = totals.GetValueOrDefault((official.RefereeId, official.Role.Duty()));
            var mine = here.Where(r => r.RefereeId == official.RefereeId).ToList();
            var myRating = raterTeam is null ? null : mine.FirstOrDefault(r => r.TeamId == raterTeam);
            var clipsLeft = played && licensed && myRating is not null && myRating.IsBy(user.ClubId, user.CoachId) ? myRating.ClipsLeft : 0;
            result.Add(new MatchOfficialDto(
                official.RefereeId, people.GetValueOrDefault(official.RefereeId)?.Name ?? "Árbitro", official.Role,
                count == 0 ? null : Math.Round((double)sum / count, 2), count, RefereeAccess.TeamRatings(mine, match, teamMap, clips),
                myRating?.Score, myRating is { NoVote: true }, clipsLeft));
        }

        var teamName = raterTeam is { } id ? teamMap.GetValueOrDefault(id)?.Name : null;
        var competition = await competitions.GetBySeasonAsync(match.SeasonId, cancellationToken);
        return new MatchOfficialsDto(
            match.Id, MatchMapper.Ref(match.HomeTeamId, teamMap), MatchMapper.Ref(match.AwayTeamId, teamMap), competition is null ? null : RefereeCategories.Key(competition.Category), competition?.Category, played,
            played && licensed && officials.Count > 0, raterTeam is not null && !licensed, raterTeam, teamName, result);
    }
}
