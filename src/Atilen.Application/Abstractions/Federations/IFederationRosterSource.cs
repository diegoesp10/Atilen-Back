using Atilen.Domain.Federations;
using Atilen.Domain.Teams;

namespace Atilen.Application.Abstractions.Federations;

// Las fichas de jugadores que publica en su web la federación de una comunidad autónoma: una implementación por
// federación (hoy, solo la de Asturias). Las de un equipo se leen de la federación de su comunidad.
public interface IFederationRosterSource
{
    Community Community { get; }

    // Si publica las fichas de los equipos de esa categoría (la de Asturias no tiene las de 1ª y 2ª RFEF).
    bool Publishes(string category);

    // Si sabe qué equipo es en su web (se enlaza solo al descargar el acta de uno de sus partidos).
    bool Knows(Team team);

    // Los jugadores con ficha del equipo en la temporada en curso, escritos como los escribe la federación (en Asturias,
    // «APELLIDOS, NOMBRE»); null si su web no tiene el equipo. Vale la copia guardada si es de hace menos de maxAge. Va
    // con los límites de la web: si ahora no deja pedir, ProviderThrottledException con la hora a partir de la que deja.
    Task<IReadOnlyList<string>?> GetPlayersAsync(Team team, TimeSpan maxAge, CancellationToken cancellationToken);
}
