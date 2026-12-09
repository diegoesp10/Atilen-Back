using Atilen.Application.Abstractions.Teams;
using Microsoft.Extensions.Options;

namespace Atilen.Infrastructure.OfficialSheets.Asturfutbol;

// Del equipo se ofrece el enlace a su ficha en asturfutbol.es sin pedirla: solo se lee cuando su cuerpo técnico trae
// sus fichas de jugadores (AsturfutbolRosterSource).
internal sealed class AsturfutbolTeamProfileProvider(
    AsturfutbolClient client,
    IOptions<OfficialSheetOptions> options) : ITeamProfileProvider
{
    private readonly AsturfutbolOptions _settings = options.Value.Asturfutbol;

    public string ProviderName => AsturfutbolOfficialSheetProvider.Name;

    public string TeamUrl(string teamCode) =>
        client.AbsoluteUrl($"NFG_VisEquipos?cod_primaria={_settings.TeamsCode}&Codigo_Equipo={teamCode}");
}
