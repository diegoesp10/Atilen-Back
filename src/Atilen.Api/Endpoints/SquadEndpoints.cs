using Atilen.Hosting;

namespace Atilen.Api.Endpoints;

internal static class SquadEndpoints
{
    public static IEndpointRouteBuilder MapSquadEndpoints(this IEndpointRouteBuilder app)
    {
        // Toda operación sobre una plantilla concreta pasa por la puerta de licencias del equipo.
        var group = app.MapGroup("/api/squads").WithTags("Plantillas").RequireAuthorization().RequireLicense(LicenseScope.Squad);

        group.MapSquadRosterEndpoints();
        group.MapSquadMatchSheetEndpoints();
        group.MapSquadVideoAnalysisEndpoints();
        group.MapSquadInjuryEndpoints();
        group.MapSquadStatsEndpoints();

        return app;
    }
}
