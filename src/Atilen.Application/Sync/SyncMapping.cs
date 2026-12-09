using Atilen.Application.Abstractions.FootballData;
using Atilen.Application.Teams;
using Atilen.Domain.Matches;
using Atilen.Domain.Teams;

namespace Atilen.Application.Sync;

// Lo que va y viene entre los partidos y equipos de la app y lo que da el proveedor de datos: el partido guardado como
// lo da el proveedor, lo que trae el proveedor aplicado al partido y cómo se cuentan en el progreso de la sincronización.
internal static class SyncMapping
{
    public static SyncTeamRefDto Ref(Team team) => new(team.Id, team.Name, team.CrestLink());

    public static string MatchText(Match match, Team home, Team away)
    {
        var score = match.Score is { } s ? $"{s.Home}-{s.Away}" : "vs";
        var state = match.Status switch
        {
            MatchStatus.Played => "jugado",
            MatchStatus.Postponed => "aplazado",
            MatchStatus.Cancelled => "suspendido",
            MatchStatus.InProgress => "en juego",
            _ => "por jugar",
        };
        return $"J{match.Matchday} · {home.Name} {score} {away.Name} ({state})";
    }

    public static MatchSnapshot? ToSnapshot(Match match, IReadOnlyDictionary<Guid, string> externalIdByTeamId)
    {
        if (match.ExternalRef is null
            || !externalIdByTeamId.TryGetValue(match.HomeTeamId, out var home)
            || !externalIdByTeamId.TryGetValue(match.AwayTeamId, out var away))
            return null;

        return new MatchSnapshot(
            match.ExternalRef.ExternalId, match.Matchday, home, away, match.KickoffAt, match.Status,
            match.Score?.Home, match.Score?.Away, match.Venue);
    }

    public static void ApplyMatchSnapshot(Match match, MatchSnapshot snapshot, DateTimeOffset now)
    {
        // Jornada, fecha y campo se corrigen siempre (también en partidos ya jugados: antes se guardaba la fecha
        // provisional del calendario en lugar de la real).
        match.UpdateFixture(snapshot.Matchday, snapshot.KickoffAt, snapshot.Venue);

        switch (snapshot.Status)
        {
            case MatchStatus.Played when snapshot.HomeGoals is { } home && snapshot.AwayGoals is { } away:
                match.RecordResult(home, away, now);
                break;

            case MatchStatus.Postponed when match.Status != MatchStatus.Played:
                match.Postpone();
                break;

            case MatchStatus.Cancelled when match.Status != MatchStatus.Played:
                match.Cancel();
                break;

            case MatchStatus.InProgress when match.Status != MatchStatus.Played:
                match.MarkInProgress();
                break;

            case MatchStatus.Scheduled when match.Status is MatchStatus.Postponed or MatchStatus.InProgress:
                match.Reschedule(snapshot.KickoffAt);
                break;
        }
    }
}
