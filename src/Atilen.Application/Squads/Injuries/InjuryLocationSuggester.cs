using Atilen.Application.MatchReports;
using Atilen.Domain.Squads;
using Regex = System.Text.RegularExpressions.Regex;
using RegexOptions = System.Text.RegularExpressions.RegexOptions;

namespace Atilen.Application.Squads.Injuries;

// Dónde fue, según la frase de la crónica que lo cuenta (no la frase entera, donde un "lateral derecho" es una posición):
// el sitio que nombra entre los que pregunta el tipo, y el lado si dice uno solo. Gana el que encaja con todas sus palabras
// y, entre esos, el de más palabras ("quinto metatarsiano" antes que "metatarsianos"); si solo se nombra el principio
// ("el gemelo") y vale para varios del mismo grupo, el grupo. Si no se sabe, el sitio fijo del tipo o nada: precisión antes
// que cobertura, que lo confirma quien registra la lesión.
internal static class InjuryLocationSuggester
{
    private static readonly HashSet<string> StopWords = ["de", "del", "la", "las", "el", "los", "y", "o", "en", "con", "al"];
    // Palabras que encabezan muchos nombres y no dicen cuál es ("Tendón rotuliano" se nombra como "tendinitis rotuliana").
    private static readonly HashSet<string> Generic =
        ["tendon", "tendones", "ligamento", "ligamentos", "articulacion", "hueso", "huesos", "zona", "musculo", "musculos"];
    private static readonly string[] Endings = ["es", "os", "as", "s", "o", "a", "e"];
    private static readonly Regex Words = new("[a-z0-9]+", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex Left = new(@"\bizquierd", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex Right = new(@"\bderech", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static (BodySite? Site, BodySide? Side) Suggest(string phrase, InjuryTypeDefinition type, IReadOnlyList<BodySite> sites)
    {
        if (!type.AsksSite) return (null, null);
        var folded = InjuryMentionDetector.Fold(phrase);
        var tokens = Words.Matches(folded).Select(m => m.Value).ToList();
        // El sitio fijo es lo que queda si no se precisa: no compite con lo que lo precisa.
        var pool = sites.Where(s => s.Active && type.Allows(s) && s.Code != type.BaseSiteCode).ToList();
        var site = Named(tokens, pool) ?? type.BaseSite;
        if (site is null) return (null, null);

        var sided = InjuryLocation.SideSite(type, site);
        BodySide? side = sided is { Paired: true } ? (Left.IsMatch(folded), Right.IsMatch(folded)) switch
        {
            (true, false) => BodySide.Left,
            (false, true) => BodySide.Right,
            _ => null,
        } : null;
        return (site, side);
    }

    private static BodySite? Named(IReadOnlyList<string> tokens, IReadOnlyList<BodySite> pool)
    {
        if (tokens.Count == 0 || pool.Count == 0) return null;
        var scored = pool.Select(site => (Site: site, Score: Score(site.Label, tokens))).ToList();

        var full = scored.Where(s => s.Score.Full > 0).ToList();
        if (full.Count > 0)
        {
            var most = full.Max(s => s.Score.Full);
            return Pick(full.Where(s => s.Score.Full == most).Select(s => s.Site).ToList(), pool);
        }

        // Sin ninguno entero: los que tienen varias de sus palabras o la primera (la que dice qué es, no "interno").
        var partial = scored.Where(s => s.Score.Matched >= 2 || s.Score.FirstMatched).ToList();
        if (partial.Count == 0) return null;
        var best = partial.Max(s => s.Score.Matched);
        return Pick(partial.Where(s => s.Score.Matched == best).Select(s => s.Site).ToList(), pool);
    }

    // Uno solo, ese; varios del mismo grupo, el que lo precisa si es uno (y el grupo encaja también) o el grupo; si no, nada.
    private static BodySite? Pick(IReadOnlyList<BodySite> tied, IReadOnlyList<BodySite> pool)
    {
        if (tied.Count == 1) return tied[0];
        var inner = tied.Where(s => s.ParentCode is not null).ToList();
        var groups = tied.Select(s => s.ParentCode ?? s.Code).Distinct().ToList();
        if (groups.Count != 1) return null;
        if (inner.Count == 1) return inner[0];
        return pool.FirstOrDefault(s => s.Code == groups[0]);
    }

    private static (int Full, int Matched, bool FirstMatched) Score(string label, IReadOnlyList<string> tokens)
    {
        var folded = InjuryMentionDetector.Fold(label);
        var open = folded.IndexOf('(');
        var main = LabelWords(open < 0 ? folded : folded[..open]);
        var alternative = open < 0 ? [] : LabelWords(folded[(open + 1)..].TrimEnd(')'));

        var matched = main.Count(word => Matches(word, tokens));
        var full = main.Count > 0 && matched == main.Count ? main.Count : 0;
        if (alternative.Count > 0 && alternative.All(word => Matches(word, tokens)))
            full = Math.Max(full, alternative.Count);
        return (full, matched, main.Count > 0 && Matches(main[0], tokens));
    }

    private static List<string> LabelWords(string text)
    {
        var words = Words.Matches(text).Select(m => m.Value).Where(w => w.Length >= 3 && !StopWords.Contains(w)).ToList();
        var specific = words.Where(w => !Generic.Contains(w)).ToList();
        return specific.Count > 0 ? specific : words;
    }

    // Las cortas, enteras o en plural ("codo", "codos"); las largas, por su raíz sin la terminación ("rodill" para "rodillas")
    // o abreviadas en la crónica con al menos cinco letras ("isquio" por "isquiotibiales").
    private static bool Matches(string word, IReadOnlyList<string> tokens)
    {
        if (word.Length <= 5)
            return tokens.Any(t => t == word || t == word + "s" || t == word + "es" || (word.EndsWith('s') && t == word[..^1]));
        var stem = Stem(word);
        return tokens.Any(t => t.StartsWith(stem, StringComparison.Ordinal) || (t.Length >= 5 && word.StartsWith(t, StringComparison.Ordinal)));
    }

    private static string Stem(string word)
    {
        foreach (var ending in Endings)
        {
            if (word.EndsWith(ending, StringComparison.Ordinal) && word.Length - ending.Length >= 5)
                return word[..^ending.Length];
        }
        return word;
    }
}
