using Atilen.Application.MatchReports;
using Atilen.Domain.Squads;
using Regex = System.Text.RegularExpressions.Regex;
using RegexOptions = System.Text.RegularExpressions.RegexOptions;

namespace Atilen.Application.Squads.Injuries;

// El tipo del catálogo que encaja con lo que cuenta la crónica. Primero los tipos de siempre por sus palabras, del más
// concreto al más general ("esguince" y "tobillo" antes que "esguince"); si no, uno creado por el administrador cuyo nombre
// sale en la crónica; si no, «Otra».
internal static class InjuryTypeSuggester
{
    private const string Other = "Other";

    private static readonly (string Code, Regex Pattern)[] Known =
    [
        ("CruciateLigament", Pattern(@"\bcruzado")),
        ("Meniscus", Pattern(@"\bmenisco")),
        ("StressFracture", Pattern(@"\bfractura (por|de) estres")),
        ("Fracture", Pattern(@"\b(fractur|fisur)\w*|\brotura (de|del|de la) (clavicula|tibia|perone|femur|costilla\w*|nariz|tabique|dedo|mano|muneca|brazo)|\brompio (el|la) (clavicula|tibia|perone|femur|nariz|tabique|dedo|mano|muneca|brazo)")),
        ("Dislocation", Pattern(@"\b(luxa\w*|luxo|subluxa\w*|disloc\w*)|\bse le salio (el|la) (hombro|codo|rotula|dedo)")),
        ("TendonRupture", Pattern(@"\brotura (del?|de la) tendon|\brotura\b.*\baquiles|\baquiles\b.*\brot")),
        ("MuscleTear", Pattern(@"\b(rotura (fibrilar|muscular|de fibras)|desgarro\w*|pinchazo\w*)")),
        ("MuscleStrain", Pattern(@"\b(elongacion\w*|distension\w*)")),
        ("MuscleOverload", Pattern(@"\bsobrecarga")),
        ("MuscleContracture", Pattern(@"\bcontractura\w*")),
        ("AnkleSprain", Pattern(@"\b(esguince|torcedura|torcio|torcerse|ligamento\w*)\b.*\btobillo|\btobillo\b.*\b(esguince|torcedura|torcio|torcerse)\b")),
        ("KneeSprain", Pattern(@"\besguince\b.*\brodilla|\brodilla\b.*\besguince\b|\bligamento (lateral|colateral)")),
        ("Sprain", Pattern(@"\besguince")),
        ("Concussion", Pattern(@"\bconmocion")),
        ("Laceration", Pattern(@"\b(herida|brecha|corte en|puntos de sutura)")),
        ("Tendinitis", Pattern(@"\b(tendinitis|tendinopatia)")),
        ("Periostitis", Pattern(@"\bperiostitis")),
        ("PlantarFasciitis", Pattern(@"\bfascitis")),
        ("Pubalgia", Pattern(@"\b(pubalgia|osteopatia (de|del) pubis)")),
        ("LowBackPain", Pattern(@"\b(lumbalgia|lumbago)")),
        ("Contusion", Pattern(@"\b(contusion|golpe|traumatismo)")),
    ];

    public static string? Suggest(string text, IReadOnlyList<InjuryTypeDefinition> types)
    {
        var active = types.Where(t => t.Active).ToList();
        var folded = InjuryMentionDetector.Fold(text);
        foreach (var (code, pattern) in Known)
        {
            if (pattern.IsMatch(folded) && active.FirstOrDefault(t => t.Code == code) is { } known)
                return known.Code;
        }

        foreach (var type in active.Where(t => t.Code != Other && Known.All(k => k.Code != t.Code)))
        {
            var root = InjuryMentionDetector.Fold(type.Label).Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            if (root is { Length: >= 5 } && Regex.IsMatch(folded, $@"\b{Regex.Escape(root[..5])}"))
                return type.Code;
        }

        return active.FirstOrDefault(t => t.Code == Other)?.Code;
    }

    private static Regex Pattern(string pattern) => new(pattern, RegexOptions.Compiled | RegexOptions.CultureInvariant);
}
