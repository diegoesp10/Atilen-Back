using System.Globalization;
using Atilen.Domain.Common;
using Atilen.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Atilen.Infrastructure.Privacy;

// Los nombres que salen en la exportación en lugar de los identificadores internos: equipos (con su club), temporadas,
// clubes, partidos y jugadores seguidos. Cada parte apunta lo que necesita y se carga todo junto, en pocas consultas.
internal sealed class PersonalDataLabels(AppDbContext db)
{
    private const string Unknown = "(ya no existe)";

    private readonly HashSet<Guid> _teamIds = [];
    private readonly HashSet<Guid> _seasonIds = [];
    private readonly HashSet<Guid> _clubIds = [];
    private readonly HashSet<Guid> _matchIds = [];
    private readonly HashSet<Guid> _rosterEntryIds = [];

    private Dictionary<Guid, string> _teams = [];
    private Dictionary<Guid, string> _clubOfTeam = [];
    private Dictionary<Guid, string> _seasons = [];
    private Dictionary<Guid, string> _clubs = [];
    private Dictionary<Guid, string> _matches = [];
    private Dictionary<Guid, string> _rosterEntries = [];

    public void AddTeams(IEnumerable<Guid> ids) => _teamIds.UnionWith(ids);

    public void AddSeasons(IEnumerable<Guid> ids) => _seasonIds.UnionWith(ids);

    public void AddClubs(IEnumerable<Guid> ids) => _clubIds.UnionWith(ids);

    public void AddMatches(IEnumerable<Guid> ids) => _matchIds.UnionWith(ids);

    public void AddRosterEntries(IEnumerable<Guid> ids) => _rosterEntryIds.UnionWith(ids);

    public string Team(Guid id) => _teams.GetValueOrDefault(id) ?? Unknown;

    // El club al que pertenece ahora el equipo; sin club, vacío.
    public string ClubOfTeam(Guid teamId) => _clubOfTeam.GetValueOrDefault(teamId) ?? string.Empty;

    public string Season(Guid id) => _seasons.GetValueOrDefault(id) ?? Unknown;

    public string Club(Guid id) => _clubs.GetValueOrDefault(id) ?? Unknown;

    public string Match(Guid id) => _matches.GetValueOrDefault(id) ?? Unknown;

    public string? RosterEntry(Guid? id) => id is { } value ? _rosterEntries.GetValueOrDefault(value) ?? Unknown : null;

    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        var matchIds = _matchIds.ToList();
        var matches = await db.Matches.AsNoTracking()
            .Where(m => matchIds.Contains(m.Id))
            .Select(m => new { m.Id, m.HomeTeamId, m.AwayTeamId, m.KickoffAt })
            .ToListAsync(cancellationToken);
        _teamIds.UnionWith(matches.SelectMany(m => new[] { m.HomeTeamId, m.AwayTeamId }));

        var teamIds = _teamIds.ToList();
        _teams = await db.Teams.AsNoTracking()
            .Where(t => teamIds.Contains(t.Id))
            .ToDictionaryAsync(t => t.Id, t => t.Name, cancellationToken);

        var clubTeams = await db.ClubTeams.AsNoTracking()
            .Where(ct => teamIds.Contains(ct.TeamId))
            .Select(ct => new { ct.TeamId, ct.ClubId })
            .ToListAsync(cancellationToken);
        _clubIds.UnionWith(clubTeams.Select(ct => ct.ClubId));

        var clubIds = _clubIds.ToList();
        _clubs = await db.Clubs.AsNoTracking()
            .Where(c => clubIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
        _clubOfTeam = clubTeams
            .GroupBy(ct => ct.TeamId)
            .ToDictionary(g => g.Key, g => Club(g.First().ClubId));

        var seasonIds = _seasonIds.ToList();
        _seasons = await db.Seasons.AsNoTracking()
            .Where(s => seasonIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, s => s.Label, cancellationToken);

        var rosterEntryIds = _rosterEntryIds.ToList();
        _rosterEntries = await db.RosterEntries.AsNoTracking()
            .Where(r => rosterEntryIds.Contains(r.Id))
            .ToDictionaryAsync(r => r.Id, r => r.FullName, cancellationToken);

        _matches = matches.ToDictionary(
            m => m.Id,
            m => string.Create(CultureInfo.InvariantCulture, $"{Team(m.HomeTeamId)} - {Team(m.AwayTeamId)} ({SpainTime.Local(m.KickoffAt):dd-MM-yyyy})"));
    }
}
