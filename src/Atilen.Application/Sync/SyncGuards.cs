namespace Atilen.Application.Sync;

// Lo que delata que la web de datos ha cambiado y se está leyendo mal. Entonces no se toca lo guardado y la liga termina
// con el error, que deja la ejecución con errores y avisa al administrador. Cada comprobación da el motivo o null.
internal static class SyncGuards
{
    public const string Untouched = "no se ha tocado nada; puede que la web haya cambiado";

    // Equipos que bastan para comparar clasificaciones: con menos, un cambio legítimo (una sanción) pesa demasiado.
    private const int MinComparableRows = 3;

    // Ninguna liga en la web y ligas guardadas que se piden.
    public static string? NoCompetitions(int returned, int stored) =>
        returned == 0 && stored > 0 ? $"la web no ha devuelto ninguna liga y había {stored} guardadas; {Untouched}" : null;

    // Ningún partido en la web y partidos guardados en lo que se pide (la temporada o la jornada).
    public static string? NoMatches(int returned, int stored) =>
        returned == 0 && stored > 0 ? $"la web ha devuelto 0 partidos y había {stored} guardados; {Untouched}" : null;

    // Más de la mitad de los partidos con equipos que no están en la liga.
    public static string? UnknownTeams(int unknown, int total) =>
        unknown > 0 && unknown * 2 > total ? $"{unknown} de {total} partidos con equipos que no están en la liga; {Untouched}" : null;

    // La clasificación vacía con filas guardadas, o la mayoría de los equipos con menos partidos jugados que lo guardado
    // (los partidos jugados nunca bajan: las columnas se están leyendo mal).
    public static string? Standings(int returned, IReadOnlyCollection<(int Stored, int Returned)> played, int stored)
    {
        if (returned == 0 && stored > 0) return $"la web ha devuelto la clasificación vacía y había {stored} filas guardadas; {Untouched}";
        var fewer = played.Count(p => p.Returned < p.Stored);
        return played.Count >= MinComparableRows && fewer * 2 > played.Count
            ? $"{fewer} de {played.Count} equipos con menos partidos jugados que lo guardado; clasificación {Untouched}"
            : null;
    }
}

// Una comprobación de SyncGuards que no cuadra: la liga se deja como estaba.
internal sealed class SyncGuardException(string message) : Exception(message);
