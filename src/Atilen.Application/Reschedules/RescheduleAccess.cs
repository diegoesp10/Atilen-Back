using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Common;
using Atilen.Application.Licensing;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Licensing;
using Atilen.Domain.Matches;
using Atilen.Domain.Reschedules;
using Atilen.Domain.Squads;

namespace Atilen.Application.Reschedules;

// Quién habla en un cambio de horario: la cuenta del club que gestiona uno de los dos equipos del partido o un técnico vigente
// de su plantilla en la temporada del partido, con la licencia del club vigente. Nunca los jugadores; el administrador lo ve
// todo, pero solo para leer.
internal sealed class RescheduleAccess(
    ICurrentUser user, IClubStore clubs, ICoachStore coaches, ISquadStore squads, ILicenseGate licenses, TimeProvider clock)
{
    // Los equipos del partido en cuyo nombre puede hablar quien mira (ninguno si no es su club ni su cuerpo técnico).
    public async Task<IReadOnlyList<Guid>> TeamsAsync(Match match, CancellationToken cancellationToken)
    {
        if (!user.IsAuthenticated || user.IsAdmin) return [];
        var teams = new[] { match.HomeTeamId, match.AwayTeamId };
        if (user.ClubId is { } clubId)
            return await clubs.GetByIdAsync(clubId, cancellationToken) is { } club ? teams.Where(club.Manages).ToList() : [];

        if (user.CoachId is not { } coachId) return [];
        var today = SquadAccess.Today(clock);
        var result = new List<Guid>();
        foreach (var teamId in teams)
            if (await squads.GetByTeamAndSeasonAsync(teamId, match.SeasonId, cancellationToken) is { } squad && squad.IsStaff(coachId, today))
                result.Add(teamId);
        return result;
    }

    // Para leer: el equipo de quien mira (null para el administrador). Nadie más lo ve.
    public async Task<Guid?> ViewerTeamAsync(Match match, Guid? preferred, CancellationToken cancellationToken)
    {
        if (!user.IsAuthenticated) throw new UnauthenticatedException();
        if (user.IsAdmin) return null;
        var teams = await TeamsAsync(match, cancellationToken);
        if (teams.Count == 0) throw new ForbiddenException(ErrorCode.RescheduleNotAllowed);
        return preferred is { } p && teams.Contains(p) ? p : teams[0];
    }

    public async Task<bool> IsLicensedAsync(Guid teamId, CancellationToken cancellationToken) =>
        await licenses.StatusForTeamAsync(teamId, cancellationToken) != LicenseStatus.Expired;

    // Para escribir en nombre de un equipo: el suyo, con la licencia del club vigente.
    public async Task<RescheduleActor> ActorAsync(Match match, Guid? preferred, CancellationToken cancellationToken)
    {
        if (!user.IsAuthenticated) throw new UnauthenticatedException();
        if (user.IsAdmin) throw new ForbiddenException(ErrorCode.RescheduleNotAllowed);
        var teamId = await ViewerTeamAsync(match, preferred, cancellationToken) ?? throw new ForbiddenException(ErrorCode.RescheduleNotAllowed);
        if (!await IsLicensedAsync(teamId, cancellationToken)) throw new ForbiddenException(ErrorCode.RescheduleLicenseRequired);

        if (user.ClubId is { } clubId)
            return new RescheduleActor(teamId, clubId, null, user.UserId, (await clubs.GetByIdAsync(clubId, cancellationToken))?.Name ?? "Club");

        var coachId = user.CoachId!.Value;
        var coach = await coaches.GetByIdAsync(coachId, cancellationToken);
        var squad = await squads.GetByTeamAndSeasonAsync(teamId, match.SeasonId, cancellationToken);
        return new RescheduleActor(teamId, null, coachId, user.UserId, coach?.DisplayName ?? "Técnico", squad?.StaffMemberOf(coachId, SquadAccess.Today(clock))?.Role);
    }
}
