using Atilen.Domain.Highlights;
using Atilen.Domain.Referees;
using Microsoft.EntityFrameworkCore;

namespace Atilen.Infrastructure.Persistence.Stores;

internal sealed class HighlightClipStore(AppDbContext db) : IHighlightClipStore
{
    public Task<HighlightClip?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.HighlightClips.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task<IReadOnlyList<HighlightClip>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default)
    {
        var list = ids.Distinct().ToList();
        if (list.Count == 0) return [];
        return await db.HighlightClips.Where(c => list.Contains(c.Id)).ToListAsync(cancellationToken);
    }

    public Task<HighlightClip?> FindAsync(Guid videoId, decimal startSeconds, decimal endSeconds, CancellationToken cancellationToken = default) =>
        db.HighlightClips.FirstOrDefaultAsync(c => c.VideoId == videoId && c.StartSeconds == startSeconds && c.EndSeconds == endSeconds, cancellationToken);

    public Task<HighlightClip?> GetNextPendingAsync(int maxAttempts, CancellationToken cancellationToken = default) =>
        db.HighlightClips
            .Where(c => c.Status == HighlightClipStatus.Pending && c.Attempts < maxAttempts)
            .OrderBy(c => c.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<HighlightClip>> GetRenderingAsync(CancellationToken cancellationToken = default) =>
        await db.HighlightClips.Where(c => c.Status == HighlightClipStatus.Rendering).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<HighlightClip>> GetUnusedAsync(DateTimeOffset olderThan, int take, CancellationToken cancellationToken = default) =>
        await db.HighlightClips
            .Where(c => c.CreatedAt < olderThan && c.Status != HighlightClipStatus.Rendering
                && !db.Highlights.Any(h => h.ClipId == c.Id) && !RatingClips.Any(r => r.ClipId == c.Id))
            .OrderBy(c => c.CreatedAt)
            .Take(take)
            .ToListAsync(cancellationToken);

    public async Task<bool> IsInUseAsync(Guid clipId, CancellationToken cancellationToken = default) =>
        await db.Highlights.AnyAsync(h => h.ClipId == clipId, cancellationToken) || await RatingClips.AnyAsync(r => r.ClipId == clipId, cancellationToken);

    public async Task<bool> CountsForClubAsync(Guid clipId, CancellationToken cancellationToken = default) =>
        await db.Highlights.AnyAsync(h => h.ClipId == clipId && h.CoveredByClubId != null, cancellationToken)
        || await RatingClips.AnyAsync(r => r.ClipId == clipId, cancellationToken);

    // Las jugadas adjuntas a las notas a los árbitros (van dentro de cada nota).
    private IQueryable<RefereeRatingClip> RatingClips => db.Set<RefereeRating>().SelectMany(r => r.Clips);

    // Solo los que cubre algún club: los tiene alguien de su cuerpo técnico o un jugador dentro de las que le cubre, o van
    // adjuntos a una nota del equipo a un árbitro (la pone el club o su cuerpo técnico, y es pública mientras exista).
    private IQueryable<HighlightClip> Counted() =>
        db.HighlightClips.AsNoTracking()
            .Where(c => c.Status == HighlightClipStatus.Ready
                && (db.Highlights.Any(h => h.ClipId == c.Id && h.CoveredByClubId != null) || RatingClips.Any(r => r.ClipId == c.Id)));

    public async Task<IReadOnlyDictionary<Guid, long>> SizeByTeamAsync(IReadOnlyCollection<Guid>? teamIds, CancellationToken cancellationToken = default)
    {
        var query = Counted();
        if (teamIds is not null)
        {
            var list = teamIds.Distinct().ToList();
            if (list.Count == 0) return new Dictionary<Guid, long>();
            query = query.Where(c => list.Contains(c.TeamId));
        }
        return await query
            .GroupBy(c => c.TeamId)
            .Select(g => new { TeamId = g.Key, Size = g.Sum(c => c.SizeBytes) })
            .ToDictionaryAsync(x => x.TeamId, x => x.Size, cancellationToken);
    }

    public async Task<int> CountByTeamsAsync(IReadOnlyCollection<Guid> teamIds, CancellationToken cancellationToken = default)
    {
        var list = teamIds.Distinct().ToList();
        if (list.Count == 0) return 0;
        return await Counted().CountAsync(c => list.Contains(c.TeamId), cancellationToken);
    }

    // Tres consultas, no una por recorte: los recortes, las jugadas que los tienen cubiertas y las notas que los llevan.
    public async Task<IReadOnlyList<CountedClip>> GetCountedByTeamsAsync(IReadOnlyCollection<Guid> teamIds, CancellationToken cancellationToken = default)
    {
        var list = teamIds.Distinct().ToList();
        if (list.Count == 0) return [];
        var found = await Counted().Where(c => list.Contains(c.TeamId)).ToListAsync(cancellationToken);
        if (found.Count == 0) return [];

        var ids = found.Select(c => c.Id).ToList();
        var holders = (await db.Highlights.AsNoTracking()
                .Where(h => ids.Contains(h.ClipId) && h.CoveredByClubId != null)
                .Select(h => new { h.ClipId, h.Title, h.Kind, OfStaff = h.OwnerCoachId != null, h.CreatedAt })
                .ToListAsync(cancellationToken))
            .ToLookup(h => h.ClipId, h => new CountedClipHolder(h.Title, h.Kind, h.OfStaff, h.CreatedAt));
        var notes = (await RatingClips.Where(r => ids.Contains(r.ClipId)).Select(r => r.ClipId).ToListAsync(cancellationToken))
            .CountBy(id => id)
            .ToDictionary();

        return found
            .Select(c => new CountedClip(
                c, holders[c.Id].OrderByDescending(h => h.OfStaff).ThenBy(h => h.CreatedAt).ToList(), notes.GetValueOrDefault(c.Id)))
            .ToList();
    }

    public async Task<IReadOnlyList<string>> GetStorageKeysAsync(CancellationToken cancellationToken = default) =>
        await db.HighlightClips.AsNoTracking().Where(c => c.StorageKey != null).Select(c => c.StorageKey!).ToListAsync(cancellationToken);

    public Task<HighlightPoster?> GetPosterAsync(Guid clipId, CancellationToken cancellationToken = default) =>
        db.HighlightPosters.AsNoTracking().FirstOrDefaultAsync(p => p.ClipId == clipId, cancellationToken);

    public void Add(HighlightClip clip) => db.HighlightClips.Add(clip);

    public void AddPoster(HighlightPoster poster) => db.HighlightPosters.Add(poster);

    public void Remove(HighlightClip clip) => db.HighlightClips.Remove(clip);
}

internal sealed class HighlightStore(AppDbContext db) : IHighlightStore
{
    public Task<Highlight?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.Highlights.FirstOrDefaultAsync(h => h.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Highlight>> GetByOwnerAsync(Guid ownerUserId, CancellationToken cancellationToken = default) =>
        await db.Highlights.Where(h => h.OwnerUserId == ownerUserId).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Highlight>> GetByClipAsync(Guid clipId, CancellationToken cancellationToken = default) =>
        await db.Highlights.Where(h => h.ClipId == clipId).ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, HighlightCount>> CountAsync(
        IReadOnlyCollection<Guid> ownerUserIds, Guid? clubId, CancellationToken cancellationToken = default)
    {
        var ids = ownerUserIds.Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<Guid, HighlightCount>();

        // Sin club no le cubre ninguna, y eso se decide aquí: con el club nulo dentro de la consulta, EF la reduce a COUNT(NULL),
        // que SQL Server rechaza (el cupo del cuerpo técnico, o el de un jugador sin club, acababa en un 500).
        var byOwner = db.Highlights.AsNoTracking().Where(h => ids.Contains(h.OwnerUserId)).GroupBy(h => h.OwnerUserId);
        var counts = clubId is { } club
            ? byOwner.Select(g => new { UserId = g.Key, Total = g.Count(), Covered = g.Count(h => h.CoveredByClubId == club) })
            : byOwner.Select(g => new { UserId = g.Key, Total = g.Count(), Covered = 0 });
        var rows = await counts.ToDictionaryAsync(x => x.UserId, x => new HighlightCount(x.Total, x.Covered), cancellationToken);
        return ids.ToDictionary(id => id, id => rows.GetValueOrDefault(id));
    }

    // Una sola consulta agrupada por dueño: de un jugador o de alguien del cuerpo técnico.
    public async Task<HighlightClubCover> CountCoveredByClubAsync(Guid clubId, CancellationToken cancellationToken = default)
    {
        var rows = await db.Highlights.AsNoTracking()
            .Where(h => h.CoveredByClubId == clubId)
            .GroupBy(h => h.OwnerPlayerId != null)
            .Select(g => new { OfPlayer = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        return new HighlightClubCover(rows.Where(r => r.OfPlayer).Sum(r => r.Count), rows.Where(r => !r.OfPlayer).Sum(r => r.Count));
    }

    public async Task<IReadOnlyList<Highlight>> GetCoveredByClubAsync(Guid ownerPlayerId, Guid clubId, CancellationToken cancellationToken = default) =>
        await db.Highlights.Where(h => h.OwnerPlayerId == ownerPlayerId && h.CoveredByClubId == clubId).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Highlight>> GetOfPlayersByTeamsAsync(IReadOnlyCollection<Guid> teamIds, CancellationToken cancellationToken = default)
    {
        var list = teamIds.Distinct().ToList();
        if (list.Count == 0) return [];
        return await db.Highlights.AsNoTracking()
            .Where(h => h.OwnerPlayerId != null && db.HighlightClips.Any(c => c.Id == h.ClipId && list.Contains(c.TeamId)))
            .ToListAsync(cancellationToken);
    }

    public void Add(Highlight highlight) => db.Highlights.Add(highlight);

    public void Remove(Highlight highlight) => db.Highlights.Remove(highlight);
}
