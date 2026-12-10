using System.Globalization;
using Atilen.Application.Common;
using Atilen.Application.Performances;
using Atilen.Application.Squads.Suspensions;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Matches;
using Atilen.Domain.Performances;
using Atilen.Domain.Squads;

namespace Atilen.Application.Squads.MatchSheet;

// El único camino por el que se escribe el acta interna: lo usan el PUT del acta, el de los datos de equipo y el
// volcado de la propuesta del vídeo. No guarda: quien lo llama cierra la unidad de trabajo.
internal sealed class MatchSheetWriter(IPerformanceStore performances, ITeamMatchStatsStore teamStats, OfficialSheetRatings officialRatings, SuspensionReader suspensions)
{
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

    // videoActions: el volcado del vídeo dice de qué jugadores son suyas las acciones (no cuentan en la nota hasta que el
    // cuerpo técnico guarde el acta); el resto de sus líneas quedan como estaban. Sin él (el PUT del acta), quien guarda
    // hace suyas todas las líneas.
    public async Task WriteLinesAsync(
        Squad squad, Match match, SquadEditor editor, IReadOnlyList<MatchSheetEntryInput> entries, DateTimeOffset now, CancellationToken cancellationToken,
        IReadOnlySet<Guid>? videoActions = null)
    {
        PerformancePolicy.EnsureCanRecord(squad, editor, match, Squad.Today(now));

        var existing = (await performances.GetBySquadAndMatchAsync(squad.Id, match.Id, cancellationToken))
            .ToDictionary(p => p.SquadPlayerId);
        EnsureNoneChangedMeanwhile(squad, entries, existing);
        var written = new List<PlayerMatchPerformance>();
        SuspensionCalendar? sanctions = null;

        foreach (var input in entries)
        {
            var player = squad.GetPlayer(input.SquadPlayerId);
            existing.TryGetValue(player.Id, out var current);

            if (!input.Played)
            {
                if (current is not null)
                    performances.Remove(current);
                continue;
            }

            var stats = input.ToStats();

            if (current is null)
            {
                // Quien causó baja antes del partido ya no era del equipo: no puede salir en su acta.
                if (!player.WasMemberAt(match.KickoffAt))
                    throw new DomainException(ErrorCode.SquadPlayerLeftBefore, player.FullName, player.LeftOn?.ToString("dd/MM/yyyy", Spanish) ?? "");

                // Un sancionado no pudo jugar ese partido: no se le abre línea. La que ya tuviera se conserva para no
                // bloquear el acta si la sanción se supo después (el acta oficial puede tardar una semana).
                sanctions ??= await suspensions.LoadAsync(squad, cancellationToken);
                if (sanctions.On(player.Id, match.Id) is { } suspension)
                    throw new DomainException(ErrorCode.SheetPlayerSuspended, player.FullName, SuspensionReader.ReasonInSentence(suspension));

                current = PlayerMatchPerformance.Record(squad, player, match, editor, stats, now);
                performances.Add(current);
            }
            else
            {
                current.Update(stats, player, match, editor, now);
            }

            if (videoActions is null || videoActions.Contains(player.Id))
                current.MarkActionsFromVideo(videoActions is not null, player, match);
            written.Add(current);
        }

        // El dorsal y los goles encajados en el campo salen del acta oficial, no de lo que llega.
        await officialRatings.SyncAsync(squad, match, written, cancellationToken);
    }

    // Quien guarda sobre lo que leyó antes no pisa sin enterarse lo que otro (u otro móvil suyo) guardó mientras tanto: se
    // rechaza todo y se le dice de quién son esas líneas, para que las mire. Si lo que manda ya es lo que hay (reenvía
    // tras perder la respuesta), no es un conflicto.
    private static void EnsureNoneChangedMeanwhile(
        Squad squad, IReadOnlyList<MatchSheetEntryInput> entries, Dictionary<Guid, PlayerMatchPerformance> existing)
    {
        var changed = new List<string>();
        foreach (var input in entries.Where(e => e.BaseVersion is not null))
        {
            existing.TryGetValue(input.SquadPlayerId, out var current);
            if (input.BaseVersion == SheetVersion.Of(current)) continue;
            var same = input.Played ? current?.AlreadyHas(input.ToStats()) == true : current is null;
            if (!same) changed.Add(squad.GetPlayer(input.SquadPlayerId).FullName);
        }

        if (changed.Count > 0)
            throw new ConflictException(ErrorCode.SheetChangedMeanwhile, LinesOf(changed));
    }

    private static string LinesOf(List<string> names) => names.Count == 1
        ? $"la línea de {names[0]}"
        : $"las líneas de {string.Join(", ", names[..^1])} y {names[^1]}";

    // baseVersion: la versión de los datos del equipo que leyó quien guarda (ver EnsureNoneChangedMeanwhile); sin ella
    // se sobrescriben sin mirar (el volcado del vídeo).
    public async Task<TeamMatchStats> WriteTeamStatsAsync(
        Squad squad, Match match, SquadEditor editor, TeamMatchStatsData data, DateTimeOffset now, CancellationToken cancellationToken,
        string? baseVersion = null)
    {
        var current = await teamStats.GetAsync(squad.Id, match.Id, cancellationToken);
        if (baseVersion is not null && baseVersion != SheetVersion.Of(current) && current?.AlreadyHas(data) != true)
            throw new ConflictException(ErrorCode.TeamStatsChangedMeanwhile);

        if (current is null)
        {
            current = TeamMatchStats.Record(squad, match, editor, data, now);
            teamStats.Add(current);
        }
        else
        {
            current.Update(squad, match, editor, data, now);
        }

        return current;
    }
}
