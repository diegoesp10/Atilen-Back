using Atilen.Application.Common;
using Atilen.Domain.Alerts;
using Atilen.Domain.Clubs;
using Atilen.Domain.Squads;

namespace Atilen.Application.Trainings;

// Avisos al cuerpo técnico vigente y al club del equipo (si lo tiene): cada uno con su copia.
internal static class StaffAlerts
{
    // Devuelve cuántos avisos ha creado (ninguno si la plantilla se ha quedado sin cuerpo técnico y sin club).
    public static async Task<int> RaiseAsync(
        Squad squad, IClubStore clubs, IAlertStore alerts, AlertKind kind, string key, string title, string message, string? link, DateOnly? dueOn,
        TimeProvider clock, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var raised = 0;
        foreach (var member in squad.StaffOn(SquadAccess.Today(clock)))
        {
            alerts.Add(Alert.ForCoach(member.CoachId, kind, key, title, message, link, dueOn, now));
            raised++;
        }
        if (await clubs.GetByTeamAsync(squad.TeamId, cancellationToken) is { } club)
        {
            alerts.Add(Alert.ForClub(club.Id, kind, key, title, message, link, dueOn, now));
            raised++;
        }
        return raised;
    }

    // Los abiertos del cuerpo técnico y del club, de una vez.
    public static async Task<IReadOnlyList<Alert>> OpenAsync(Squad squad, IClubStore clubs, IAlertStore alerts, string keyPrefix, TimeProvider clock, CancellationToken cancellationToken)
    {
        var club = await clubs.GetByTeamAsync(squad.TeamId, cancellationToken);
        var coaches = squad.StaffOn(SquadAccess.Today(clock)).Select(m => m.CoachId).Distinct().ToList();
        return await alerts.GetOpenByKeyPrefixAsync(keyPrefix, [], coaches, club?.Id, cancellationToken);
    }

    public static async Task ResolveAsync(Squad squad, IClubStore clubs, IAlertStore alerts, string keyPrefix, TimeProvider clock, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        foreach (var alert in await OpenAsync(squad, clubs, alerts, keyPrefix, clock, cancellationToken))
            alert.Resolve(now);
    }
}
