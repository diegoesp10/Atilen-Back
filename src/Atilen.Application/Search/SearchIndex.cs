using System.Diagnostics;
using System.Globalization;

namespace Atilen.Application.Search;

// Quién busca: sus equipos suben en los resultados y solo él ve sus plantillas internas (las de su cuerpo técnico o la
// suya como jugador y, para un club, todas las de sus equipos).
internal sealed record SearchViewer(IReadOnlySet<Guid> OwnTeamIds, IReadOnlySet<Guid> VisibleSquadIds, IReadOnlySet<Guid> ClubTeamIds, bool SeesAll = false)
{
    public bool CanSee(Guid squadId, Guid? teamId) => SeesAll || VisibleSquadIds.Contains(squadId) || teamId is { } team && ClubTeamIds.Contains(team);
}

internal sealed record SearchHit(SearchDoc Doc, double Score, string Link, IReadOnlyList<string> Badges);

internal sealed record SearchOutcome(IReadOnlyList<string> Terms, bool Partial, IReadOnlyList<SearchHit> Hits, double ElapsedMs);

// Índice en memoria: documentos y, por cada palabra, dónde aparece. Buscar recorre el vocabulario una vez por palabra de
// la búsqueda (prefijos y erratas) y suma lo encontrado en cada documento.
internal sealed class SearchIndex
{
    private readonly List<SearchDoc> _docs;
    private readonly string[] _vocabulary;
    private readonly Dictionary<string, List<(int Doc, int Field)>> _postings;
    // Ficha publicada → su jugador en una plantilla interna (para llevar a su perfil a quien puede verlo).
    private readonly Dictionary<Guid, (Guid SquadId, Guid SquadPlayerId, Guid TeamId)> _rosterInSquads;

    public DateTimeOffset BuiltAt { get; }
    public int Count => _docs.Count;

    internal SearchIndex(List<SearchDoc> docs, Dictionary<Guid, (Guid, Guid, Guid)> rosterInSquads, DateTimeOffset builtAt)
    {
        _docs = docs;
        _rosterInSquads = rosterInSquads;
        BuiltAt = builtAt;
        _postings = [];
        for (var d = 0; d < docs.Count; d++)
            for (var f = 0; f < docs[d].Fields.Length; f++)
                foreach (var word in docs[d].Fields[f])
                {
                    if (!_postings.TryGetValue(word, out var list)) _postings[word] = list = [];
                    list.Add((d, f));
                }
        _vocabulary = [.. _postings.Keys];
    }

    public static SearchIndex Build(SearchCorpus corpus, DateTimeOffset now) => SearchIndexBuilder.Build(corpus, now);

    public SearchOutcome Search(string query, SearchViewer viewer, string? type)
    {
        var watch = Stopwatch.StartNew();
        var terms = SearchText.QueryTokens(query);
        if (terms.Length == 0 || terms.All(t => t.Length < 2 && !t.All(char.IsDigit)))
            return new SearchOutcome(terms, false, [], 0);

        var required = terms.Where(t => !SearchText.IsGeneric(t)).ToArray();
        if (required.Length == 0) required = terms;
        var requiredIndex = required.Select(t => Array.IndexOf(terms, t)).ToArray();

        // best[doc][término] = mejor coincidencia ponderada; sides[doc][término] = en qué equipo de un partido ha
        // coincidido (1 = local, 2 = visitante, 3 = los dos).
        var best = new Dictionary<int, double[]>();
        var sides = new Dictionary<int, int[]>();
        for (var q = 0; q < terms.Length; q++)
        {
            foreach (var word in _vocabulary)
            {
                var similarity = SearchText.Similarity(terms[q], word);
                if (similarity <= 0) continue;
                foreach (var (doc, field) in _postings[word])
                {
                    var d = _docs[doc];
                    if (type is not null && d.Type != type) continue;
                    var weight = d.Type == SearchTypes.Match && field < 2 ? 1.0 : SearchDoc.FieldWeights[field];
                    var score = similarity * weight * (SearchText.IsGeneric(terms[q]) ? 0.4 : 1);
                    if (!best.TryGetValue(doc, out var scores)) best[doc] = scores = new double[terms.Length];
                    if (score > scores[q]) scores[q] = score;
                    if (d.Type == SearchTypes.Match && field < 2)
                    {
                        if (!sides.TryGetValue(doc, out var side)) sides[doc] = side = new int[terms.Length];
                        side[q] |= field + 1;
                    }
                }
            }
        }

        var normalizedQuery = string.Join(' ', terms);
        IEnumerable<SearchHit> Collect(int missingAllowed) => best
            .Where(kv => requiredIndex.Count(q => kv.Value[q] <= 0) <= missingAllowed)
            .Select(kv => Score(kv.Key, kv.Value, sides.GetValueOrDefault(kv.Key), terms, normalizedQuery, viewer))
            .OfType<SearchHit>();

        var hits = Collect(0).ToList();
        var partial = false;
        if (hits.Count == 0 && required.Length >= 2)
        {
            hits = Collect(1).ToList();
            partial = hits.Count > 0;
        }

        // A igual puntuación, por título en orden alfabético del idioma de la petición (tildes y eñes en su sitio), no ordinal.
        var titles = CultureInfo.CurrentCulture.CompareInfo;
        hits.Sort((a, b) => b.Score.CompareTo(a.Score) is var c && c != 0 ? c : titles.Compare(a.Doc.Title, b.Doc.Title));
        return new SearchOutcome(terms, partial, hits, watch.Elapsed.TotalMilliseconds);
    }

    private SearchHit? Score(int index, double[] scores, int[]? sides, string[] terms, string normalizedQuery, SearchViewer viewer)
    {
        var doc = _docs[index];
        if (doc.RestrictedToSquadId is { } squad && !viewer.CanSee(squad, doc.TeamId)) return null;

        // Un partido solo sale si la búsqueda nombra a cada equipo con una palabra propia («nalón roces»): «real avilés»
        // es un equipo, no el Real Avilés – Real Unión, y una letra suelta no nombra a nadie.
        if (doc.Type == SearchTypes.Match)
        {
            bool Names(int side) => sides is not null
                && Enumerable.Range(0, terms.Length).Any(q => sides[q] == side && terms[q].Length >= 3 && !SearchText.IsGeneric(terms[q]));
            if (!Names(1) || !Names(2)) return null;
        }

        var score = scores.Sum() / terms.Length * 10 + doc.Prior;
        if (doc.NormalizedTitle == normalizedQuery) score += 4;
        else if (doc.NormalizedTitle.StartsWith(normalizedQuery, StringComparison.Ordinal)) score += 2;

        var badges = doc.Badges.ToList();
        var link = doc.Link;
        if (doc.TeamId is { } team && viewer.OwnTeamIds.Contains(team) || doc.AwayTeamId is { } away && viewer.OwnTeamIds.Contains(away))
        {
            score += 1.5;
            badges.Insert(0, doc.Type is SearchTypes.Player or SearchTypes.Coach ? "De tu equipo" : doc.Type == SearchTypes.Match ? "Partido tuyo" : "Tu equipo");
        }
        if (doc.RestrictedToSquadId is not null && doc.Type == SearchTypes.Player) badges.Insert(0, "Tu plantilla");

        // La ficha publicada de un jugador de una plantilla que puedes ver lleva a su perfil interno.
        if (doc.RosterEntryId is { } entry && _rosterInSquads.TryGetValue(entry, out var inSquad) && viewer.CanSee(inSquad.SquadId, inSquad.TeamId))
        {
            link = $"/plantillas/{inSquad.SquadId}/jugadores/{inSquad.SquadPlayerId}";
            if (!badges.Contains("Tu plantilla")) badges.Insert(0, "Tu plantilla");
            score += 0.5;
        }

        return new SearchHit(doc, Math.Round(score, 3), link, badges);
    }
}
