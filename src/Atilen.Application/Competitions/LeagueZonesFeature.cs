using System.ComponentModel;
using Atilen.Application.Abstractions.FootballData;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Jobs;
using Atilen.Domain.Common;
using Atilen.Domain.Competitions;

namespace Atilen.Application.Competitions;

public sealed record LeagueZoneDto(
    int Position,
    [property: Description("Champion, DirectPromotion, PromotionPlayoff, RelegationPlayoff, Relegation u Other.")]
    LeagueZoneKind Kind,
    [property: Description("Como lo llama la web: «Ascenso directo», «Promoción de ascenso», «Descenso»...")]
    string Label,
    [property: Description("Color #rrggbb con el que la web marca el puesto.")]
    string Color)
{
    public static LeagueZoneDto From(SeasonZone zone) => new(zone.Position, zone.Kind, zone.Label, zone.Color);
}

public sealed record SyncLeagueZonesCommand : ICommand<LeagueZonesSynced>;

// Errors: lo que delata que la web ha cambiado (deja la ejecución con errores y avisa al administrador).
public sealed record LeagueZonesSynced(int Leagues, int Updated, int Failed, IReadOnlyList<string> Errors);

// Plazas de la clasificación de cada liga del proveedor en su temporada en curso (una página por liga). Solo se escribe si
// algo ha cambiado; si la web no responde, se queda lo que había.
internal sealed class SyncLeagueZonesHandler(
    IFootballDataProvider provider,
    ICompetitionStore competitions,
    ISeasonZoneStore zones,
    IJobProgress progress,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<SyncLeagueZonesCommand, LeagueZonesSynced>
{
    private const string Job = JobNames.LeagueZones;

    public async Task<LeagueZonesSynced> Handle(SyncLeagueZonesCommand command, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var leagues = (await competitions.GetAllAsync(cancellationToken))
            .Where(c => c.ExternalRef?.Provider == provider.ProviderName && c.CurrentSeason is not null)
            .ToList();

        var (updated, failed, done) = (0, 0, 0);
        var errors = new List<string>();
        foreach (var competition in leagues)
        {
            progress.Step(Job, competition.Name, done++, leagues.Count);
            var published = await provider.GetLeagueZonesAsync(competition.ExternalRef!.ExternalId, cancellationToken);
            if (published is null)
            {
                failed++;
                progress.Event(Job, $"{competition.Name}: no se pudo leer su clasificación; se quedan las plazas que había", JobEventTone.Warning);
                continue;
            }

            var season = competition.CurrentSeason!;
            var stored = (await zones.GetBySeasonAsync(season.Id, cancellationToken)).ToDictionary(z => z.Position);
            var wanted = published.GroupBy(z => z.Position).Select(g => g.First()).ToDictionary(z => z.Position);
            // Una liga no deja de tener plazas a mitad de temporada: si la web ya no marca ninguna, se está leyendo mal.
            if (wanted.Count == 0 && stored.Count > 0)
            {
                failed++;
                var problem = $"{competition.Name}: la web no marca ningún puesto y había {stored.Count} guardados; no se ha tocado nada; puede que la web haya cambiado";
                errors.Add(problem);
                progress.Event(Job, problem, JobEventTone.Warning);
                continue;
            }
            if (stored.Count == wanted.Count && stored.Values.All(z => wanted.TryGetValue(z.Position, out var data) && z.Matches(data)))
            {
                progress.Event(Job, $"{competition.Name}: sin cambios · {Describe(wanted.Values)}");
                continue;
            }

            foreach (var zone in stored.Values.Where(z => !wanted.ContainsKey(z.Position))) zones.Remove(zone);
            foreach (var data in wanted.Values)
            {
                if (stored.TryGetValue(data.Position, out var zone)) zone.Update(data, now);
                else zones.Add(SeasonZone.Create(season.Id, data, now));
            }
            updated++;
            progress.Event(Job, $"{competition.Name}: {(stored.Count == 0 ? "plazas nuevas" : "plazas cambiadas")} · {Describe(wanted.Values)}", JobEventTone.Success);
        }

        if (updated > 0) await unitOfWork.SaveChangesAsync(cancellationToken);
        progress.Step(Job, null, leagues.Count, leagues.Count);
        // Una liga que no se puede leer puede ser pasajero; ninguna, no.
        if (leagues.Count > 1 && failed == leagues.Count && errors.Count == 0)
            errors.Add($"No se ha podido leer la clasificación de ninguna de las {leagues.Count} ligas; se quedan las plazas que había; puede que la web haya cambiado");
        return new LeagueZonesSynced(leagues.Count, updated, failed, errors);
    }

    // «Ascenso directo 1.º-3.º · Descenso 15.º-20.º», en el orden de la clasificación.
    private static string Describe(IEnumerable<LeagueZoneData> zones)
    {
        var parts = zones
            .OrderBy(z => z.Position)
            .GroupBy(z => z.Label)
            .Select(g =>
            {
                var (first, last) = (g.Min(z => z.Position), g.Max(z => z.Position));
                return first == last ? $"{g.Key} {first}.º" : $"{g.Key} {first}.º-{last}.º";
            })
            .ToList();
        return parts.Count > 0 ? string.Join(" · ", parts) : "la web no marca ningún puesto";
    }
}
