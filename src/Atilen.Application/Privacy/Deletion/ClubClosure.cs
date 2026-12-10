using Atilen.Application.Common;
using Atilen.Domain.Clubs;
using Atilen.Domain.Squads;

namespace Atilen.Application.Privacy.Deletion;

// Al cumplirse la baja de un club, el club se cierra («se guarda cerrado», decidido por Diego el 10-12-2026): sus
// plantillas siguen en la base sin que nadie las vea, por si el club vuelve y reclama sus equipos (ReopenClosedSquads), y
// se borran pasado su plazo. Sus técnicos dejan de serlo (los nombramientos vigentes se revocan); los jugadores no se
// tocan, para cuando se reabra.
internal sealed class ClubClosure(IClubStore clubs, ISquadStore squads, ICoachAppointmentStore appointments, TimeProvider clock)
{
    public async Task<ErasureTarget> CloseAsync(Guid userId, Guid clubId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var club = await clubs.GetByIdAsync(clubId, cancellationToken);
        if (club is not null)
        {
            var teamIds = club.Teams.Select(t => t.TeamId).ToList();
            if (teamIds.Count > 0)
            {
                foreach (var squad in await squads.GetByTeamIdsAsync(teamIds, cancellationToken))
                    squad.Close(now);
            }
            club.Close(now);
        }

        var today = SquadAccess.Today(clock);
        foreach (var appointment in await appointments.GetByClubAsync(clubId, cancellationToken))
        {
            if (!appointment.IsRevoked && appointment.ValidUntil >= today) appointment.Revoke(now);
        }

        return new ErasureTarget(userId, null, null, [], ClubId: clubId);
    }
}
