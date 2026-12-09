using System.Globalization;
using Atilen.Domain.Common;

namespace Atilen.Domain.Referees;

// Árbitro, asistente o cuarto árbitro. Es una entidad de referencia: sale de las actas de la federación («Apellidos,
// Nombre») y de futbolasturiano.es («Nombre Apellidos», con su slug de /official/), y se identifica por el nombre
// normalizado en el orden natural para que las dos fuentes den la misma persona.
public sealed class Referee : AggregateRoot
{
    public string Name { get; private set; } = string.Empty;
    public string NormalizedName { get; private set; } = string.Empty;
    // Slug de su ficha en futbolasturiano.es, si lo publica.
    public string? Slug { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    private Referee() { }

    public static Referee Create(string name, string? slug, DateTimeOffset now)
    {
        var display = DisplayName(name);
        return new Referee
        {
            Id = NewId(),
            Name = Guard.NotEmpty(display, "árbitro", 150),
            NormalizedName = Normalize(display),
            Slug = CleanSlug(slug),
            CreatedAt = now,
        };
    }

    public void LinkSlug(string? slug) => Slug ??= CleanSlug(slug);

    private static readonly HashSet<string> Particles = new(StringComparer.OrdinalIgnoreCase) { "de", "del", "la", "las", "los", "y" };

    // «Ovies García, Sara» → «Sara Ovies García»; los nombres en mayúsculas pasan a mayúscula inicial y las partículas
    // de los apellidos van en minúscula («David del Valle Prieto»).
    public static string DisplayName(string name)
    {
        var clean = string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var comma = clean.IndexOf(',');
        if (comma > 0) clean = $"{clean[(comma + 1)..].Trim()} {clean[..comma].Trim()}".Trim();
        if (!clean.Any(char.IsLower)) clean = CultureInfo.GetCultureInfo("es-ES").TextInfo.ToTitleCase(clean.ToLowerInvariant());
        var words = clean.Split(' ');
        return string.Join(' ', words.Select((word, i) => i > 0 && i < words.Length - 1 && Particles.Contains(word) ? word.ToLowerInvariant() : word));
    }

    public static string Normalize(string name) => NameNormalizer.Normalize(DisplayName(name));

    private static string? CleanSlug(string? slug) => string.IsNullOrWhiteSpace(slug) ? null : Guard.NotEmpty(slug.Trim().ToLowerInvariant(), "slug", 150);
}
