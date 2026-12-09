using Atilen.Domain.Referees;
using FluentValidation;

namespace Atilen.Application.Referees;

// Guarda el equipo arbitral de un partido venga de donde venga. Los árbitros se reconocen por el nombre normalizado
// (en el orden natural), así que la misma persona es una sola aunque cada web la escriba a su manera. La federación
// manda (authoritative); futbolasturiano.es solo rellena lo que falta y aporta el slug de su ficha.
internal sealed class MatchOfficialsWriter(IRefereeStore referees, TimeProvider clock)
{
    private readonly Dictionary<string, Referee> _known = [];

    public async Task<int> ApplyAsync(Guid matchId, IReadOnlyList<MatchOfficialData> officials, string source, bool authoritative, CancellationToken cancellationToken)
    {
        if (officials.Count == 0) return 0;
        var now = clock.GetUtcNow();
        var current = await referees.GetOfficialsAsync(matchId, cancellationToken);
        var changed = 0;
        foreach (var data in officials)
        {
            var referee = await ResolveAsync(data, now, cancellationToken);
            var existing = current.FirstOrDefault(o => o.Role == data.Role);
            if (existing is null)
            {
                referees.AddOfficial(MatchOfficial.Assign(matchId, referee.Id, data.Role, source, now));
                changed++;
            }
            else if (existing.RefereeId != referee.Id && (authoritative || existing.Source == source))
            {
                existing.Reassign(referee.Id, source, now);
                changed++;
            }
        }
        return changed;
    }

    // Lo que la federación designa para un partido por jugar: sustituye a lo designado antes (puede cambiar hasta el día
    // del partido) y quita las funciones que ya no publica. Devuelve cuántas funciones han cambiado.
    public async Task<int> DesignateAsync(Guid matchId, IReadOnlyList<MatchOfficialData> designated, string source, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var current = await referees.GetDesignationsAsync(matchId, cancellationToken);
        var changed = 0;
        foreach (var data in designated)
        {
            var referee = await ResolveAsync(data, now, cancellationToken);
            if (current.FirstOrDefault(d => d.Role == data.Role) is { } existing)
            {
                if (existing.Change(referee.Id, now)) changed++;
            }
            else
            {
                referees.AddDesignation(RefereeDesignation.Designate(matchId, referee.Id, data.Role, source, now));
                changed++;
            }
        }

        foreach (var withdrawn in current.Where(d => designated.All(x => x.Role != d.Role)))
        {
            referees.RemoveDesignation(withdrawn);
            changed++;
        }
        return changed;
    }

    private async Task<Referee> ResolveAsync(MatchOfficialData data, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var key = Referee.Normalize(data.Name);
        if (!_known.TryGetValue(key, out var referee))
        {
            referee = await referees.GetByNormalizedNameAsync(key, cancellationToken);
            if (referee is null)
            {
                referee = Referee.Create(data.Name, data.Slug, now);
                referees.Add(referee);
            }
            _known[key] = referee;
        }
        referee.LinkSlug(data.Slug);
        return referee;
    }
}
