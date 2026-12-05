using Atilen.Domain.Common;

namespace Atilen.Domain.Federations;

// Las diecisiete comunidades autónomas de España y las dos ciudades autónomas (Ceuta y Melilla): cada una tiene su federación
// de fútbol, que organiza sus ligas autonómicas. Es una lista fija: no se crean ni se borran.
public enum Community
{
    Andalucia = 1,
    Aragon = 2,
    Asturias = 3,
    Baleares = 4,
    Canarias = 5,
    Cantabria = 6,
    CastillaLaMancha = 7,
    CastillaYLeon = 8,
    Cataluna = 9,
    Ceuta = 10,
    ComunidadValenciana = 11,
    Extremadura = 12,
    Galicia = 13,
    LaRioja = 14,
    Madrid = 15,
    Melilla = 16,
    Murcia = 17,
    Navarra = 18,
    PaisVasco = 19,
}

public static class Communities
{
    // Con la que trabaja hoy la app: la de un equipo del que no se sabe nada más.
    public const Community Default = Community.Asturias;

    public static IReadOnlyList<Community> All { get; } = Enum.GetValues<Community>();

    public static bool IsDefined(Community community) => Enum.IsDefined(community);

    public static string NameOf(Community community) => Catalog[community].Name;

    // La comunidad de un nombre de comunidad o de provincia, en castellano o en la lengua de la comunidad, con artículo o sin
    // él («Principado de Asturias», «Araba/Álava», «A Coruña», «Illes Balears»); null si no es ninguna.
    public static Community? Find(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        foreach (var part in text.Split(['/', '(', ')', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var key = Key(part);
            if (key.Length == 0) continue;
            if (ByAlias.TryGetValue(key, out var community)) return community;
            foreach (var prefix in Prefixes)
                if (key.StartsWith(prefix, StringComparison.Ordinal) && ByAlias.TryGetValue(key[prefix.Length..], out community))
                    return community;
        }
        return null;
    }

    private sealed record Entry(string Name, string[] Aliases);

    // Nombre que se enseña y, después, cómo se puede escribir la comunidad y cada una de sus provincias.
    private static readonly Dictionary<Community, Entry> Catalog = new()
    {
        [Community.Andalucia] = new("Andalucía", ["Andalucía", "Almería", "Cádiz", "Córdoba", "Granada", "Huelva", "Jaén", "Málaga", "Sevilla"]),
        [Community.Aragon] = new("Aragón", ["Aragón", "Huesca", "Teruel", "Zaragoza"]),
        [Community.Asturias] = new("Asturias", ["Asturias", "Oviedo"]),
        [Community.Baleares] = new("Islas Baleares", ["Islas Baleares", "Illes Balears", "Baleares", "Balears", "Mallorca", "Menorca", "Ibiza", "Eivissa", "Formentera"]),
        [Community.Canarias] = new("Canarias", ["Canarias", "Islas Canarias", "Las Palmas", "Palmas", "Santa Cruz de Tenerife", "Tenerife", "Gran Canaria"]),
        [Community.Cantabria] = new("Cantabria", ["Cantabria", "Santander"]),
        [Community.CastillaLaMancha] = new("Castilla-La Mancha", ["Castilla-La Mancha", "Castilla La Mancha", "Albacete", "Ciudad Real", "Cuenca", "Guadalajara", "Toledo"]),
        [Community.CastillaYLeon] = new("Castilla y León", ["Castilla y León", "Castilla León", "Ávila", "Burgos", "León", "Palencia", "Salamanca", "Segovia", "Soria", "Valladolid", "Zamora"]),
        [Community.Cataluna] = new("Cataluña", ["Cataluña", "Catalunya", "Barcelona", "Girona", "Gerona", "Lleida", "Lérida", "Tarragona"]),
        [Community.Ceuta] = new("Ceuta", ["Ceuta"]),
        [Community.ComunidadValenciana] = new("Comunidad Valenciana", ["Comunidad Valenciana", "Comunitat Valenciana", "Valenciana", "Valencia", "València", "Alicante", "Alacant", "Castellón", "Castelló", "Castellón de la Plana"]),
        [Community.Extremadura] = new("Extremadura", ["Extremadura", "Badajoz", "Cáceres"]),
        [Community.Galicia] = new("Galicia", ["Galicia", "A Coruña", "La Coruña", "Coruña", "Lugo", "Ourense", "Orense", "Pontevedra"]),
        [Community.LaRioja] = new("La Rioja", ["La Rioja", "Rioja", "Logroño"]),
        [Community.Madrid] = new("Madrid", ["Madrid", "Comunidad de Madrid"]),
        [Community.Melilla] = new("Melilla", ["Melilla"]),
        [Community.Murcia] = new("Región de Murcia", ["Región de Murcia", "Murcia"]),
        [Community.Navarra] = new("Navarra", ["Navarra", "Nafarroa", "Comunidad Foral de Navarra", "Pamplona"]),
        [Community.PaisVasco] = new("País Vasco", ["País Vasco", "Euskadi", "Euskal Herria", "Álava", "Araba", "Gipuzkoa", "Guipúzcoa", "Bizkaia", "Vizcaya"]),
    };

    // Lo que puede ir delante del nombre sin cambiarlo: «Provincia de León», «Ciudad Autónoma de Ceuta», «Principado de Asturias».
    private static readonly string[] Prefixes =
    [
        "provincia de ", "comunidad autonoma de ", "comunidad autonoma del ", "comunidad de ", "comunidad del ",
        "ciudad autonoma de ", "principado de ", "region de ", "comunidad foral de ", "federacion de ", "federacion ",
    ];

    private static readonly Dictionary<string, Community> ByAlias = BuildAliases();

    private static Dictionary<string, Community> BuildAliases()
    {
        var result = new Dictionary<string, Community>(StringComparer.Ordinal);
        foreach (var (community, entry) in Catalog)
            foreach (var key in entry.Aliases.Prepend(entry.Name).Select(Key))
                if (result.TryGetValue(key, out var other) && other != community)
                    throw new InvalidOperationException($"«{key}» no puede ser de {other} y de {community} a la vez.");
                else
                    result[key] = community;
        return result;
    }

    private static string Key(string text) => NameNormalizer.Normalize(text);
}
