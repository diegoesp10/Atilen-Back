using Microsoft.Extensions.Options;
using Atilen.Application.Abstractions.Federations;
using Atilen.Domain.Federations;
using Atilen.Domain.Teams;

namespace Atilen.Infrastructure.OfficialSheets.Asturfutbol;

// Las fichas de la federación asturiana (asturfutbol.es): la tabla «Jugadores» de la ficha del equipo, una sola petición
// por equipo, con el cliente y los límites de las actas (tandas, sesión nueva por tanda, caché). Solo se pide cuando el
// cuerpo técnico de una plantilla quiere traer sus fichas; nunca en segundo plano.
internal sealed class AsturfutbolRosterSource(AsturfutbolClient client, IOptions<OfficialSheetOptions> options) : IFederationRosterSource
{
    private readonly AsturfutbolOptions _settings = options.Value.Asturfutbol;

    public Community Community => Community.Asturias;

    public bool Publishes(string category) => AsturfutbolOfficialSheetProvider.PublishesCategory(category);

    public bool Knows(Team team) => TeamCode(team) is not null;

    public async Task<IReadOnlyList<string>?> GetPlayersAsync(Team team, TimeSpan maxAge, CancellationToken cancellationToken)
    {
        if (TeamCode(team) is not { } code) return null;

        var html = await client.GetHtmlAsync($"NFG_VisEquipos?cod_primaria={_settings.TeamsCode}&Codigo_Equipo={code}", cancellationToken, maxAge: maxAge);
        return html is null ? null : AsturfutbolPages.ParseTeamPlayers(html);
    }

    // El código del equipo en la federación sale de las páginas de jornada, al buscar sus actas.
    private static string? TeamCode(Team team) =>
        team.OfficialRef is { } official && official.Provider == AsturfutbolOfficialSheetProvider.Name
        && official.ExternalId.Length > 0 && official.ExternalId.All(char.IsAsciiDigit)
            ? official.ExternalId
            : null;
}
