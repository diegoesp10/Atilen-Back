using Atilen.Domain.Squads;

namespace Atilen.Application.Clubs.ManageTeams;

// El club que se dio de baja vuelve (con otra cuenta) y reclama sus equipos: sus plantillas cerradas se reabren como
// estaban. Un jugador que mientras tanto se ha ido a otra plantilla queda en esta «De baja» (cada jugador está en una sola
// plantilla a la vez); los técnicos se nombran de nuevo.
internal static class ClosedSquadReopening
{
    public static async Task ReopenAsync(ISquadStore squads, IReadOnlyCollection<Guid> teamIds, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (teamIds.Count == 0) return;

        foreach (var squad in (await squads.GetByTeamIdsAsync(teamIds, cancellationToken)).Where(s => s.IsClosed))
        {
            foreach (var entry in squad.ActivePlayers.Where(p => p.PlayerId is not null).ToList())
            {
                if (await squads.GetByPlayerAsync(entry.PlayerId!.Value, cancellationToken) is { } elsewhere && elsewhere.Id != squad.Id)
                    squad.RemovePlayer(entry.Id, now);
            }
            squad.Reopen();
        }
    }
}
