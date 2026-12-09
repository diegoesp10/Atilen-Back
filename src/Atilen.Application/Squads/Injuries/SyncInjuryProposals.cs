using System.Globalization;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.OfficialSheets;
using Atilen.Application.Trainings;
using Atilen.Domain.Alerts;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Matches;
using Atilen.Domain.MatchReports;
using Atilen.Domain.OfficialSheets;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;

namespace Atilen.Application.Squads.Injuries;

public sealed record SyncInjuryProposalsCommand : ICommand<InjuryProposalsSynced>;

public sealed record InjuryProposalsSynced(int Mentions, int Created, int Refreshed, int Expired = 0);

// Las posibles lesiones de las crónicas (copiadas de los datos reales) para las plantillas de este entorno: cada jugador
// nombrado se busca en la plantilla de su equipo por su línea del acta oficial (como en el resto de la app) y, si no tiene
// ya una lesión de esos días, se le propone al club y al cuerpo técnico con un aviso. No llama a ninguna web.
internal sealed class SyncInjuryProposalsHandler(
    IMatchReportStore reports,
    IMatchStore matches,
    ITeamStore teams,
    ISquadStore squads,
    IOfficialSheetStore sheets,
    IInjuryStore injuries,
    IInjuryProposalStore proposals,
    IClubStore clubs,
    IAlertStore alerts,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<SyncInjuryProposalsCommand, InjuryProposalsSynced>
{
    internal const int LookBackDays = 21;
    // Las que nadie registró (pendientes o descartadas) se borran a los 60 días de detectarse, con su aviso si seguía abierto.
    // Una pendiente se retira antes si la crónica ya no lo cuenta (se corrigió o ya no se lee así).
    internal static readonly TimeSpan Keep = TimeSpan.FromDays(60);
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

    public async Task<InjuryProposalsSynced> Handle(SyncInjuryProposalsCommand command, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var expired = await RetireAsync(now, cancellationToken);
        var mentions = await reports.GetUpdatedSinceAsync(now.AddDays(-LookBackDays), cancellationToken);
        if (mentions.Count == 0)
        {
            if (expired > 0) await unitOfWork.SaveChangesAsync(cancellationToken);
            return new InjuryProposalsSynced(0, 0, 0, expired);
        }

        var matchIds = mentions.Select(m => m.MatchId).Distinct().ToList();
        var matchMap = (await matches.GetByIdsAsync(matchIds, cancellationToken)).ToDictionary(m => m.Id);
        var sheetMap = (await sheets.GetAvailableLinesByMatchIdsAsync(matchIds, cancellationToken)).ToDictionary(s => s.MatchId);
        var existing = (await proposals.GetByMatchesAsync(matchIds, cancellationToken)).ToDictionary(p => (p.SquadId, p.MatchId, p.SquadPlayerId));
        var names = (await teams.GetByIdsAsync(matchMap.Values.SelectMany(m => new[] { m.HomeTeamId, m.AwayTeamId }).Distinct(), cancellationToken))
            .ToDictionary(t => t.Id, t => t.Name);
        var bySeason = new Dictionary<Guid, IReadOnlyList<Squad>>();
        var squadInjuries = new Dictionary<Guid, IReadOnlyList<PlayerInjury>>();
        int created = 0, refreshed = 0;

        foreach (var group in mentions.GroupBy(m => m.MatchId))
        {
            if (!matchMap.TryGetValue(group.Key, out var match) || !sheetMap.TryGetValue(group.Key, out var sheet)) continue;
            if (!bySeason.TryGetValue(match.SeasonId, out var seasonSquads))
                bySeason[match.SeasonId] = seasonSquads = await squads.GetBySeasonAsync(match.SeasonId, cancellationToken);

            foreach (var side in group.GroupBy(m => m.Side))
            {
                var teamId = side.Key == MatchSide.Home ? match.HomeTeamId : match.AwayTeamId;
                foreach (var squad in seasonSquads.Where(s => s.TeamId == teamId))
                {
                    var byLine = SheetMatcher.Match(squad.ActivePlayers, sheet.LinesOf(side.Key))
                        .GroupBy(pair => pair.Value.NormalizedName)
                        .ToDictionary(g => g.Key, g => g.First().Key);
                    foreach (var mention in side)
                    {
                        if (!byLine.TryGetValue(mention.NormalizedName, out var squadPlayerId)) continue;
                        if (existing.TryGetValue((squad.Id, match.Id, squadPlayerId), out var proposal))
                        {
                            if (proposal.Refresh(mention)) refreshed++;
                            continue;
                        }

                        if (!squadInjuries.TryGetValue(squad.Id, out var current))
                            squadInjuries[squad.Id] = current = await injuries.GetBySquadAsync(squad.Id, cancellationToken);
                        if (AlreadyRecorded(current, squadPlayerId, match.Id, CallUps.DayOf(match.KickoffAt))) continue;

                        var player = squad.ActivePlayers.First(p => p.Id == squadPlayerId);
                        proposal = InjuryProposal.Create(squad.Id, squadPlayerId, mention, now);
                        proposals.Add(proposal);
                        existing[(squad.Id, match.Id, squadPlayerId)] = proposal;
                        created++;
                        await RaiseAsync(squad, player, match, proposal, names, cancellationToken);
                    }
                }
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new InjuryProposalsSynced(mentions.Count, created, refreshed, expired);
    }

    private async Task<int> RetireAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var expired = (await proposals.GetExpiredAsync(now - Keep, cancellationToken)).ToList();
        var pending = await proposals.GetPendingAsync(cancellationToken);
        if (pending.Count > 0)
        {
            var stored = (await reports.GetStoredByMatchesAsync(pending.Select(p => p.MatchId).Distinct().ToList(), cancellationToken))
                .Select(m => m.Id)
                .ToHashSet();
            expired.AddRange(pending.Where(p => !stored.Contains(p.MentionId) && expired.All(e => e.Id != p.Id)));
        }

        foreach (var group in expired.GroupBy(p => p.SquadId))
        {
            if (group.Any(p => p.IsPending) && await squads.GetByIdAsync(group.Key, cancellationToken) is { } squad)
            {
                foreach (var open in group.Where(p => p.IsPending))
                    await StaffAlerts.ResolveAsync(squad, clubs, alerts, InjuryProposalAccess.KeyFor(open.Id), clock, cancellationToken);
            }
            foreach (var proposal in group)
                proposals.Remove(proposal);
        }
        return expired.Count;
    }

    // Ya la apuntaron: dice que fue en ese partido, sigue de baja o tiene un parte de esos días.
    internal static bool AlreadyRecorded(IEnumerable<PlayerInjury> current, Guid squadPlayerId, Guid matchId, DateOnly matchDay) =>
        current.Any(i => i.SquadPlayerId == squadPlayerId
            && (i.MatchId == matchId || i.IsActive || i.StartedOn >= matchDay.AddDays(-1) && i.StartedOn <= matchDay.AddDays(7)));

    private async Task RaiseAsync(
        Squad squad, SquadPlayer player, Match match, InjuryProposal proposal, IReadOnlyDictionary<Guid, string> names, CancellationToken cancellationToken)
    {
        var fixture = $"{names.GetValueOrDefault(match.HomeTeamId, "?")} - {names.GetValueOrDefault(match.AwayTeamId, "?")}";
        var day = TimeZoneInfo.ConvertTime(match.KickoffAt, TrainingClock.Zone).ToString("dd/MM", Spanish);
        await StaffAlerts.RaiseAsync(squad, clubs, alerts, AlertKind.InjuryProposal, InjuryProposalAccess.KeyFor(proposal.Id),
            $"{player.FullName}: posible lesión",
            $"La crónica del partido {fixture} ({day}) cuenta que se lesionó: «{proposal.Phrase}». Regístrala o descártala en las lesiones de la plantilla.",
            $"/plantillas/{squad.Id}#lesiones", null, clock, cancellationToken);
    }
}
