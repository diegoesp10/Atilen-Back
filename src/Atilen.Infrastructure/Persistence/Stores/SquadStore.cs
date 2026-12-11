using Atilen.Domain.Squads;
using Microsoft.EntityFrameworkCore;

namespace Atilen.Infrastructure.Persistence.Stores;

internal sealed class SquadStore(AppDbContext db) : ISquadStore
{
    // Como en ClubStore: la puerta de licencia lee la plantilla antes que el handler, y cada lectura son tres consultas
    // (plantilla, cuerpo técnico y fichas). Con seguimiento sirve la que ya tiene el contexto; en las lecturas sin
    // seguimiento, la que se leyó durante el ámbito.
    private readonly Dictionary<Guid, Squad?> _readById = [];
    private readonly Dictionary<(Guid, Guid?, Guid?, Guid?, DateOnly), SquadAccessRow?> _access = [];

    private bool Reading => db.ChangeTracker.QueryTrackingBehavior != QueryTrackingBehavior.TrackAll;

    public async Task<Squad?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (db.Squads.Local.FindEntry(id) is { State: not EntityState.Detached } tracked) return tracked.Entity;
        if (!Reading) return await db.Squads.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
        if (_readById.TryGetValue(id, out var cached)) return cached;
        return _readById[id] = await db.Squads.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
    }

    public Task<Squad?> GetByTeamAndSeasonAsync(Guid teamId, Guid seasonId, CancellationToken cancellationToken = default) =>
        db.Squads.FirstOrDefaultAsync(s => s.TeamId == teamId && s.SeasonId == seasonId, cancellationToken);

    public Task<Squad?> GetByInviteCodeAsync(string inviteCode, CancellationToken cancellationToken = default) =>
        db.Squads.FirstOrDefaultAsync(s => s.ClosedAt == null
            && s.Players.Any(p => p.InviteCode == inviteCode && p.Status == SquadPlayerStatus.Active && p.PlayerId == null), cancellationToken);

    public async Task<IReadOnlyList<Squad>> GetByCoachAsync(Guid coachId, DateOnly today, CancellationToken cancellationToken = default) =>
        await db.Squads
            .Where(s => s.ClosedAt == null && s.Staff.Any(m => m.CoachId == coachId && m.LeftAt == null && (m.ValidUntil == null || m.ValidUntil >= today)))
            .OrderByDescending(s => s.CreatedAt)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<SquadRef>> GetRefsByCoachAsync(Guid coachId, DateOnly today, CancellationToken cancellationToken = default) =>
        await db.Squads.AsNoTracking()
            .Where(s => s.ClosedAt == null && s.Staff.Any(m => m.CoachId == coachId && m.LeftAt == null && (m.ValidUntil == null || m.ValidUntil >= today)))
            .OrderByDescending(s => s.CreatedAt)
            .Select(s => new SquadRef(s.Id, s.TeamId, s.SeasonId, s.Visibility))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<SquadRef>> GetRefsBySeasonAsync(Guid seasonId, CancellationToken cancellationToken = default) =>
        await db.Squads.AsNoTracking()
            .Where(s => s.SeasonId == seasonId)
            .Select(s => new SquadRef(s.Id, s.TeamId, s.SeasonId, s.Visibility))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<SquadRef>> GetRefsAsync(IEnumerable<Guid> teamIds, IEnumerable<Guid> seasonIds, CancellationToken cancellationToken = default)
    {
        var teams = teamIds.Distinct().ToList();
        var seasons = seasonIds.Distinct().ToList();
        if (teams.Count == 0 || seasons.Count == 0) return [];
        return await db.Squads.AsNoTracking()
            .Where(s => teams.Contains(s.TeamId) && seasons.Contains(s.SeasonId))
            .Select(s => new SquadRef(s.Id, s.TeamId, s.SeasonId, s.Visibility))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, int>> CountActivePlayersAsync(IEnumerable<Guid> squadIds, CancellationToken cancellationToken = default)
    {
        var ids = squadIds.Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<Guid, int>();
        return await db.SquadPlayers.AsNoTracking()
            .Where(p => ids.Contains(p.SquadId) && p.Status == SquadPlayerStatus.Active)
            .GroupBy(p => p.SquadId)
            .Select(g => new { SquadId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.SquadId, x => x.Count, cancellationToken);
    }

    public async Task<IReadOnlyList<Squad>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default)
    {
        var list = ids.Distinct().ToList();
        if (list.Count == 0) return [];
        return await db.Squads.Where(s => list.Contains(s.Id)).ToListAsync(cancellationToken);
    }

    public Task<Squad?> GetByPlayerAsync(Guid playerId, CancellationToken cancellationToken = default) =>
        db.Squads.FirstOrDefaultAsync(
            s => s.ClosedAt == null && s.Players.Any(p => p.PlayerId == playerId && p.Status == SquadPlayerStatus.Active),
            cancellationToken);

    public async Task<IReadOnlyList<Squad>> GetAllByPlayerAsync(Guid playerId, CancellationToken cancellationToken = default) =>
        await db.Squads.Where(s => s.Players.Any(p => p.PlayerId == playerId)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Squad>> GetAllByCoachAsync(Guid coachId, CancellationToken cancellationToken = default) =>
        await db.Squads.Where(s => s.Staff.Any(m => m.CoachId == coachId && m.LeftAt == null)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Squad>> GetBySeasonAsync(Guid seasonId, CancellationToken cancellationToken = default) =>
        await db.Squads.Where(s => s.SeasonId == seasonId).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<SquadPlayerName>> GetActivePlayerNamesAsync(CancellationToken cancellationToken = default) =>
        await db.Set<SquadPlayer>().AsNoTracking()
            .Where(p => p.Status == SquadPlayerStatus.Active)
            .Select(p => new SquadPlayerName(p.SquadId, p.Id, p.NormalizedName))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Squad>> GetWithPlayersMissingPositionAsync(CancellationToken cancellationToken = default) =>
        await db.Squads
            .Where(s => s.Players.Any(p => p.Status == SquadPlayerStatus.Active && p.Position == null))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Squad>> GetByTeamIdsAsync(IEnumerable<Guid> teamIds, Guid seasonId, CancellationToken cancellationToken = default)
    {
        var list = teamIds.Distinct().ToList();
        if (list.Count == 0) return [];

        return await db.Squads
            .Where(s => s.SeasonId == seasonId && list.Contains(s.TeamId))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Squad>> GetByTeamIdsAsync(IEnumerable<Guid> teamIds, CancellationToken cancellationToken = default)
    {
        var list = teamIds.Distinct().ToList();
        if (list.Count == 0) return [];

        return await db.Squads.Where(s => list.Contains(s.TeamId)).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> GetIdsClosedBeforeAsync(DateTimeOffset cutoff, int max, CancellationToken cancellationToken = default) =>
        await db.Squads.AsNoTracking()
            .Where(s => s.ClosedAt != null && s.ClosedAt < cutoff)
            .Where(s => !db.MatchVideos.Any(v => v.SquadId == s.Id && v.DeletedAt == null) && !db.VideoUploads.Any(u => u.SquadId == s.Id))
            .OrderBy(s => s.ClosedAt)
            .Select(s => s.Id)
            .Take(max)
            .ToListAsync(cancellationToken);

    // La puerta de licencia la pide antes que el handler: la segunda vez, la del ámbito.
    public async Task<SquadAccessRow?> GetAccessAsync(
        Guid squadId, Guid? coachId, Guid? playerId, Guid? clubId, DateOnly today, CancellationToken cancellationToken = default)
    {
        var key = (squadId, coachId, playerId, clubId, today);
        if (_access.TryGetValue(key, out var cached)) return cached;
        return _access[key] = await db.Squads.AsNoTracking()
            .Where(s => s.Id == squadId)
            // Una plantilla cerrada (su club se dio de baja) no la lleva ni la ve nadie.
            .Select(s => new SquadAccessRow(
                s.Id, s.TeamId, s.SeasonId,
                s.ClosedAt == null && coachId != null && s.Staff.Any(m => m.CoachId == coachId && m.LeftAt == null && (m.ValidUntil == null || m.ValidUntil >= today)),
                s.ClosedAt == null && playerId != null && s.Players.Any(p => p.PlayerId == playerId && p.Status == SquadPlayerStatus.Active),
                s.ClosedAt == null && clubId != null && db.ClubTeams.Any(t => t.ClubId == clubId && t.TeamId == s.TeamId)))
            .FirstOrDefaultAsync(cancellationToken);
    }

    // Siete lecturas pequeñas, sin seguimiento: las listas son de la plantilla (decenas de filas) y las actas, solo el
    // recuento y la última vez que cambiaron.
    public async Task<SquadStampRow?> GetStampRowAsync(Guid squadId, CancellationToken cancellationToken = default)
    {
        var head = await db.Squads.AsNoTracking()
            .Where(s => s.Id == squadId)
            .Select(s => new { s.TeamId, s.SeasonId, s.Visibility, s.CallUpSize })
            .FirstOrDefaultAsync(cancellationToken);
        if (head is null) return null;

        var players = await db.SquadPlayers.AsNoTracking()
            .Where(p => p.SquadId == squadId)
            .Select(p => new SquadStampPlayer(p.Id, p.FullName, p.Position, p.PlayerId, p.InviteCode, p.Status, p.LeftAt))
            .ToListAsync(cancellationToken);
        var staff = await db.SquadStaff.AsNoTracking()
            .Where(m => m.SquadId == squadId)
            .Select(m => new SquadStampStaff(m.CoachId, m.Role, m.LeftAt, m.ValidUntil))
            .ToListAsync(cancellationToken);
        var injuries = await db.PlayerInjuries.AsNoTracking()
            .Where(i => i.SquadId == squadId)
            .Select(i => new SquadStampItem(i.Id, i.UpdatedAt))
            .ToListAsync(cancellationToken);
        var documents = await db.InjuryDocuments.AsNoTracking()
            .Where(d => d.SquadId == squadId)
            .Select(d => new SquadStampItem(d.Id, d.UploadedAt))
            .ToListAsync(cancellationToken);
        var proposals = await db.Set<InjuryProposal>().AsNoTracking()
            .Where(p => p.SquadId == squadId)
            .Select(p => new SquadStampItem(p.Id, p.DecidedAt ?? p.DetectedAt))
            .ToListAsync(cancellationToken);

        var sheets = await db.Performances.AsNoTracking()
            .Where(p => p.SquadId == squadId)
            .GroupBy(_ => 1)
            .Select(g => new SquadStampTally(g.Count(), g.Max(p => (DateTimeOffset?)p.UpdatedAt)))
            .FirstOrDefaultAsync(cancellationToken);
        var official = await db.OfficialSheets.AsNoTracking()
            .Where(o => o.FetchedAt != null && db.Matches.Any(m =>
                m.Id == o.MatchId && m.SeasonId == head.SeasonId && (m.HomeTeamId == head.TeamId || m.AwayTeamId == head.TeamId)))
            .GroupBy(_ => 1)
            .Select(g => new SquadStampTally(g.Count(), g.Max(o => o.FetchedAt)))
            .FirstOrDefaultAsync(cancellationToken);

        return new SquadStampRow(
            head.Visibility, head.CallUpSize, players, staff, injuries, documents, proposals,
            sheets ?? new SquadStampTally(0, null), official ?? new SquadStampTally(0, null));
    }

    public void Add(Squad squad) => db.Squads.Add(squad);
}
