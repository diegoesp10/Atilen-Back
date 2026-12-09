using System.Globalization;
using Atilen.Domain.Matches;
using Atilen.Domain.Players;
using Atilen.Domain.Squads;

namespace Atilen.Application.Search;

// El índice a partir del corpus: un documento por liga, equipo, club, árbitro, técnico, jugador, plantilla y partido,
// con lo que enseña el resultado, sus palabras por campo y su peso.
internal static class SearchIndexBuilder
{
    public static SearchIndex Build(SearchCorpus corpus, DateTimeOffset now)
    {
        var docs = new List<SearchDoc>();
        var competitions = corpus.Competitions.ToDictionary(c => c.Id);
        var teams = corpus.Teams.ToDictionary(t => t.Id);
        var teamClub = corpus.Clubs.SelectMany(c => c.TeamIds.Select(t => (t, c))).GroupBy(x => x.t).ToDictionary(g => g.Key, g => g.First().c);

        foreach (var c in corpus.Competitions)
        {
            var group = c.Group is { Length: > 0 } g ? $"Grupo {g}" : null;
            docs.Add(new SearchDoc
            {
                Type = SearchTypes.Competition, Id = c.Id, Title = c.Name, NormalizedTitle = SearchText.Normalize(c.Name),
                Subtitle = Join($"{c.Teams} equipos", c.Region, c.SeasonLabel is null ? null : $"Temporada {c.SeasonLabel}",
                    c.Played > 0 ? $"{c.Played} partidos jugados" : null),
                Link = $"/liga?competition={c.Id}", ImageKind = "league",
                Meta = c.Matchdays > 0 ? $"{c.Matchdays} jornadas" : null,
                Prior = 1.2 - Math.Min(c.SortOrder, 20) * 0.01,
                Fields = [SearchText.WithOrdinals(SearchText.Tokens(c.Name)), SearchText.WithOrdinals(SearchText.Tokens($"{c.Category} {group} liga {c.Region}")), []],
            });
        }

        foreach (var t in corpus.Teams)
        {
            var competition = t.CompetitionId is { } cid ? competitions.GetValueOrDefault(cid) : null;
            var club = teamClub.GetValueOrDefault(t.Id);
            docs.Add(new SearchDoc
            {
                Type = SearchTypes.Team, Id = t.Id, Title = t.Name, NormalizedTitle = SearchText.Normalize(t.Name),
                Subtitle = competition is null ? "Sin liga en curso"
                    : Join(competition.Name, t.Position is { } p ? $"{p}º con {t.Points ?? 0} puntos" : null),
                Link = $"/equipos/{t.Id}", ImageUrl = t.CrestUrl, ImageKind = "crest",
                // El club verificado lleva su insignia; el que tiene cuenta sin verificar, solo la etiqueta.
                Badges = club is null || club.VerifiedAt is not null ? [] : ["Club en Atilen"],
                VerifiedAt = club?.VerifiedAt,
                Prior = competition is null ? 0.4 : 1.0,
                Fields = [SearchText.Tokens(t.Name), SearchText.Tokens(t.ShortName), SearchText.WithOrdinals(SearchText.Tokens(competition?.Name))],
                TeamId = t.Id,
            });
        }

        foreach (var c in corpus.Clubs)
        {
            var clubTeams = c.TeamIds.Select(id => teams.GetValueOrDefault(id)).OfType<CorpusTeam>().ToList();
            var first = clubTeams.FirstOrDefault();
            if (first is null) continue;
            docs.Add(new SearchDoc
            {
                Type = SearchTypes.Club, Id = c.Id, Title = c.Name, NormalizedTitle = SearchText.Normalize(c.Name),
                Subtitle = clubTeams.Count == 1 ? "Club con cuenta · 1 equipo" : $"Club con cuenta · {clubTeams.Count} equipos: {string.Join(", ", clubTeams.Select(t => t.Name))}",
                Link = $"/equipos/{first.Id}", ImageUrl = clubTeams.Select(t => t.CrestUrl).FirstOrDefault(u => u is not null), ImageKind = "crest",
                Prior = 0.8,
                VerifiedAt = c.VerifiedAt,
                Fields = [SearchText.Tokens(c.Name), SearchText.Tokens(string.Join(' ', clubTeams.Select(t => t.Name))), []],
                TeamId = first.Id,
            });
        }

        foreach (var r in corpus.Referees ?? [])
        {
            docs.Add(new SearchDoc
            {
                Type = SearchTypes.Referee, Id = r.Id, Title = r.Name, NormalizedTitle = SearchText.Normalize(r.Name),
                Subtitle = string.Join(" · ", new[] { r.Assistant ? "Asistente" : "Árbitro", r.Category, r.Matches == 1 ? "1 partido" : $"{r.Matches} partidos" }.OfType<string>()),
                Link = $"/arbitros/{r.Id}", ImageKind = "referee", Prior = 0.6,
                Fields = [SearchText.Tokens(r.Name), [], []],
            });
        }

        foreach (var c in corpus.Coaches ?? [])
        {
            // Los equipos de ahora primero; si ya no está en ninguno, el último en que estuvo.
            var stints = c.Teams.Where(t => teams.ContainsKey(t.TeamId))
                .OrderByDescending(t => t.Current).ThenByDescending(t => t.ValidUntil).ToList();
            var current = stints.Where(t => t.Current).ToList();
            var shown = current.Count > 0 ? current : stints.Take(1).ToList();
            var main = shown.FirstOrDefault();
            var mainTeam = main is null ? null : teams[main.TeamId];
            var roles = string.Join(" · ", shown.Select(t => $"{RoleLabel(t.Role)} de {teams[t.TeamId].Name}"));
            docs.Add(new SearchDoc
            {
                Type = SearchTypes.Coach, Id = c.Id, Title = c.Name, NormalizedTitle = SearchText.Normalize(c.Name),
                Subtitle = shown.Count == 0 ? "Cuerpo técnico" : current.Count > 0 ? roles : $"Antes: {roles}",
                Link = $"/tecnicos/{c.Id}", ImageUrl = c.PhotoUrl, ImageKind = "photo", SecondaryImageUrl = mainTeam?.CrestUrl,
                Prior = current.Count > 0 ? 0.5 : 0.3,
                VerifiedAt = c.VerifiedAt,
                Fields = [
                    SearchText.Tokens(c.Name),
                    SearchText.Tokens(string.Join(' ', stints.Select(t => teams[t.TeamId].Name).Distinct())),
                    SearchText.Tokens(string.Join(' ', stints.Select(t => RoleLabel(t.Role)).Distinct()) + " cuerpo tecnico"),
                ],
                TeamId = current.Count > 0 ? mainTeam?.Id : null,
            });
        }

        foreach (var p in corpus.Players)
        {
            if (!teams.TryGetValue(p.TeamId, out var team)) continue;
            docs.Add(PlayerDoc(p.EntryId, p.FullName, p.Position, null, p.PhotoUrl, team, $"/equipos/{team.Id}/jugadores/{p.EntryId}", null, p.EntryId, p.VerifiedAt));
        }

        var rosterInSquads = new Dictionary<Guid, (Guid, Guid, Guid)>();
        var rosterIds = corpus.Players.Select(p => p.EntryId).ToHashSet();
        foreach (var s in corpus.Squads)
        {
            if (!teams.TryGetValue(s.TeamId, out var team)) continue;
            docs.Add(new SearchDoc
            {
                Type = SearchTypes.Squad, Id = s.Id, Title = $"Plantilla de {team.Name}", NormalizedTitle = SearchText.Normalize(team.Name),
                Subtitle = Join($"Temporada {s.SeasonLabel}", s.Players.Count == 1 ? "1 jugador" : $"{s.Players.Count} jugadores"),
                Link = $"/plantillas/{s.Id}", ImageUrl = team.CrestUrl, ImageKind = "crest", Prior = 1.5,
                Fields = [SearchText.Tokens(team.Name), SearchText.Tokens($"plantilla {team.ShortName}"), []],
                TeamId = team.Id, RestrictedToSquadId = s.Id,
            });

            foreach (var player in s.Players)
            {
                if (player.RosterEntryId is { } entry && rosterIds.Contains(entry))
                {
                    rosterInSquads[entry] = (s.Id, player.Id, team.Id);
                    continue;
                }
                docs.Add(PlayerDoc(player.Id, player.FullName, player.Position, player.ShirtNumber, player.PhotoUrl, team,
                    $"/plantillas/{s.Id}/jugadores/{player.Id}", s.Id, null, player.VerifiedAt));
            }
        }

        foreach (var m in corpus.Matches)
        {
            if (!teams.TryGetValue(m.HomeTeamId, out var home) || !teams.TryGetValue(m.AwayTeamId, out var away)) continue;
            var competition = competitions.GetValueOrDefault(m.CompetitionId);
            var played = m.Status == MatchStatus.Played && m.HomeGoals is not null;
            docs.Add(new SearchDoc
            {
                Type = SearchTypes.Match, Id = m.Id, Title = $"{home.Name} – {away.Name}", NormalizedTitle = SearchText.Normalize($"{home.Name} {away.Name}"),
                Subtitle = Join(competition?.Name, $"Jornada {m.Matchday}", m.Status switch
                {
                    MatchStatus.Postponed => "Aplazado",
                    MatchStatus.Cancelled => "Suspendido",
                    MatchStatus.InProgress => "En juego",
                    _ => null,
                }),
                Link = $"/partidos/{m.Id}", ImageUrl = home.CrestUrl, SecondaryImageUrl = away.CrestUrl, ImageKind = "match",
                Meta = played ? $"{m.HomeGoals}-{m.AwayGoals}" : "vs", Date = m.KickoffAt,
                // Los más cercanos a hoy (la última jornada y la próxima) van primero.
                Prior = 0.2 + 1.0 / (1 + Math.Abs((m.KickoffAt - now).TotalDays) / 10),
                Fields = [SearchText.Tokens(home.Name), SearchText.Tokens(away.Name), SearchText.Tokens($"{competition?.Name} j{m.Matchday} jornada {m.Matchday}")],
                TeamId = home.Id, AwayTeamId = away.Id,
            });
        }

        return new SearchIndex(docs, rosterInSquads, now);
    }

    private static SearchDoc PlayerDoc(
        Guid id, string name, Position? position, int? shirt, string? photo, CorpusTeam team, string link, Guid? squadId, Guid? rosterEntryId,
        DateTimeOffset? verifiedAt) => new()
        {
            VerifiedAt = verifiedAt,
            Type = SearchTypes.Player, Id = id, Title = name, NormalizedTitle = SearchText.Normalize(name),
            Subtitle = Join(team.Name, PositionLabel(position), shirt is { } n ? $"Dorsal {n}" : null),
            Link = link, ImageUrl = photo, ImageKind = "photo", SecondaryImageUrl = team.CrestUrl,
            Prior = 0.3,
            Fields = [SearchText.Tokens(name), SearchText.Tokens(team.Name), shirt is { } d ? [d.ToString(CultureInfo.InvariantCulture), $"dorsal{d}"] : []],
            TeamId = team.Id, RestrictedToSquadId = squadId, RosterEntryId = rosterEntryId,
        };

    private static string RoleLabel(StaffRole role) => role switch
    {
        StaffRole.HeadCoach => "Entrenador",
        StaffRole.AssistantCoach => "Segundo entrenador",
        StaffRole.Delegate => "Delegado",
        StaffRole.Physio => "Fisio",
        StaffRole.Analyst => "Analista",
        _ => "Cuerpo técnico",
    };

    private static string? PositionLabel(Position? position) => position switch
    {
        Position.Goalkeeper => "Portero",
        Position.Defender => "Defensa",
        Position.Midfielder => "Centrocampista",
        Position.Forward => "Delantero",
        _ => null,
    };

    private static string Join(params string?[] parts) => string.Join(" · ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
}
