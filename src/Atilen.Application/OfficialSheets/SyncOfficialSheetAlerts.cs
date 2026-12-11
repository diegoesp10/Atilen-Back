using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Trainings;
using Atilen.Domain.Alerts;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Matches;
using Atilen.Domain.OfficialSheets;
using Atilen.Domain.Performances;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;

namespace Atilen.Application.OfficialSheets;

public sealed record SyncOfficialSheetAlertsCommand : ICommand<OfficialSheetAlertsSynced>;

public sealed record OfficialSheetAlertsSynced(int Matches, int Raised);

// Cuando llega el acta oficial cerrada de un partido, se avisa por igual a los dos equipos que lo jugaron (a su club y a
// su cuerpo técnico, si están en la app). Con su acta interna escrita, de si coincide con la de la federación o de cuántas
// discrepancias tiene, para revisarlas en el comparador; sin ella, de que ya puede rellenarla, precargada con la oficial.
// Una vez por partido y equipo, y solo de las actas cerradas en los últimos Recent (las de antes ya se sabían). No llama a
// ninguna web: lee lo copiado de los datos reales.
internal sealed class SyncOfficialSheetAlertsHandler(
    IOfficialSheetStore sheets,
    IMatchStore matches,
    ITeamStore teams,
    ISquadStore squads,
    IClubStore clubs,
    IPerformanceStore performances,
    IAlertStore alerts,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<SyncOfficialSheetAlertsCommand, OfficialSheetAlertsSynced>
{
    public const string KeyPrefix = "official-sheet:";
    internal static readonly TimeSpan Recent = TimeSpan.FromDays(3);

    public static string Key(Guid matchId, Guid teamId) => $"{KeyPrefix}{matchId:N}:{teamId:N}";

    public static string Link(Guid squadId, Guid matchId, bool compare) =>
        $"/plantillas/{squadId}/partidos/{matchId}?tab={(compare ? "comparador" : "interna")}";

    public async Task<OfficialSheetAlertsSynced> Handle(SyncOfficialSheetAlertsCommand command, CancellationToken cancellationToken)
    {
        var closed = await sheets.GetClosedSinceAsync(clock.GetUtcNow() - Recent, cancellationToken);
        if (closed.Count == 0) return new OfficialSheetAlertsSynced(0, 0);

        int matchCount = 0, raised = 0;
        foreach (var match in await matches.GetByIdsAsync(closed, cancellationToken))
        {
            if (match.Status == MatchStatus.Cancelled) continue;
            var sent = (await alerts.GetAllByKeyPrefixAsync($"{KeyPrefix}{match.Id:N}:", cancellationToken)).Select(a => a.Key).ToHashSet();
            var pending = new List<Squad>();
            foreach (var teamId in new[] { match.HomeTeamId, match.AwayTeamId })
                if (!sent.Contains(Key(match.Id, teamId)) && await squads.GetByTeamAndSeasonAsync(teamId, match.SeasonId, cancellationToken) is { } squad)
                    pending.Add(squad);
            if (pending.Count == 0 || await sheets.GetByMatchAsync(match.Id, cancellationToken) is not { IsAvailable: true } sheet) continue;

            var names = (await teams.GetByIdsAsync([match.HomeTeamId, match.AwayTeamId], cancellationToken)).ToDictionary(t => t.Id, t => t.Name);
            var fixture = $"{names.GetValueOrDefault(match.HomeTeamId, "?")} - {names.GetValueOrDefault(match.AwayTeamId, "?")} (jornada {match.Matchday})";
            var any = false;
            foreach (var squad in pending)
            {
                var recorded = (await performances.GetBySquadAndMatchAsync(squad.Id, match.Id, cancellationToken)).ToDictionary(p => p.SquadPlayerId);
                var comparison = recorded.Count == 0 ? null : SheetComparison.Of(squad, match, sheet, recorded);
                var created = await StaffAlerts.RaiseAsync(squad, clubs, alerts, AlertKind.OfficialSheetArrived, Key(match.Id, squad.TeamId),
                    "Ha llegado el acta oficial", Message(fixture, comparison), Link(squad.Id, match.Id, comparison is not null), null, clock, cancellationToken);
                raised += created;
                any |= created > 0;
            }
            if (any) matchCount++;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new OfficialSheetAlertsSynced(matchCount, raised);
    }

    // El mismo aviso para los dos equipos; cada uno con lo que dice el comparador de su acta interna.
    private static string Message(string fixture, SheetComparison? comparison)
    {
        var lead = $"La federación ha publicado el acta cerrada de {fixture}.";
        if (comparison is null)
            return $"{lead} El acta interna del equipo sigue sin rellenar: al abrirla se precarga con ella (titularidad, minutos, goles y tarjetas).";
        return comparison.Differences switch
        {
            0 => $"{lead} Coincide con el acta interna del equipo en titularidad, minutos, goles y tarjetas.",
            1 => $"{lead} El acta interna del equipo tiene 1 discrepancia con ella: revísala en el comparador.",
            var n => $"{lead} El acta interna del equipo tiene {n} discrepancias con ella: revísalas en el comparador.",
        };
    }
}
