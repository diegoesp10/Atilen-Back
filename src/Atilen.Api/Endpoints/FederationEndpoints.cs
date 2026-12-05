using Atilen.Application.Abstractions.Identity;
using Atilen.Domain.Federations;
using Atilen.Repository.Federations;

namespace Atilen.Api.Endpoints;

// Las federaciones de fútbol: la nacional (RFEF) y la de cada comunidad autónoma, con el correo al que la app manda los
// cambios de horario acordados. El administrador pone los correos; cada equipo ve las dos suyas.
internal static class FederationEndpoints
{
    public static IEndpointRouteBuilder MapFederationEndpoints(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/admin/federations").WithTags("Admin").RequireAuthorization(AuthClaims.AdminPolicy);

        admin.MapGet("/", (IFederationsRepository federations, CancellationToken ct) => federations.ListAsync(ct))
            .WithName("ListFederations")
            .WithSummary("Federaciones y sus correos")
            .WithDescription("Solo administradores. La Federación Nacional y la de cada comunidad autónoma (las diecisiete y Ceuta y Melilla, por orden alfabético), con el correo al que la app manda los cambios de horario acordados de sus ligas. Sin correo, los clubes imprimen el acuerdo y lo presentan ellos.");

        admin.MapPut("/national", (FederationRequest request, IFederationsRepository federations, CancellationToken ct) =>
                federations.SetNationalAsync(request, ct))
            .WithName("SetNationalFederation")
            .WithSummary("Poner o quitar el correo de la Federación Nacional")
            .WithDescription("Solo administradores. Para los cambios de horario de las ligas nacionales. Con email vacío se quita. Devuelve todas las federaciones.")
            .ProducesValidationProblem();

        admin.MapPut("/communities/{community}", (Community community, FederationRequest request, IFederationsRepository federations, CancellationToken ct) =>
                federations.SetCommunityAsync(community, request, ct))
            .WithName("SetCommunityFederation")
            .WithSummary("Poner o quitar el correo de la federación de una comunidad")
            .WithDescription("Solo administradores. community es el nombre de la lista fija (Asturias, Madrid, PaisVasco…). Para los cambios de horario de las ligas autonómicas de esa comunidad. Con email vacío se quita. Devuelve todas las federaciones.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);

        app.MapGet("/api/teams/{teamId:guid}/federations", (Guid teamId, IFederationsRepository federations, CancellationToken ct) =>
                federations.GetForTeamAsync(teamId, ct))
            .WithTags("Equipos")
            .RequireAuthorization()
            .WithName("GetTeamFederations")
            .WithSummary("Las federaciones de un equipo")
            .WithDescription("La Federación Nacional y la de la comunidad del equipo, con sus correos. La comunidad es la que ha elegido su club; si no, la de la provincia de su ficha o la de su liga; si no, Asturias. Cualquier cuenta: los correos de las federaciones son públicos.")
            .ProducesProblem(StatusCodes.Status404NotFound);

        var club = app.MapGroup("/api/clubs/me/federations").WithTags("Clubes").RequireAuthorization();

        club.MapGet("/", (IFederationsRepository federations, CancellationToken ct) => federations.GetMyClubAsync(ct))
            .WithName("GetMyClubFederations")
            .WithSummary("Las federaciones de mi club")
            .WithDescription("Solo cuentas de club. La comunidad de su federación (la elegida o la que sale sola por la provincia o la liga de sus equipos), la Federación Nacional y la de esa comunidad, y la lista de comunidades para elegir.")
            .ProducesProblem(StatusCodes.Status403Forbidden);

        club.MapPut("/", (ClubCommunityRequest request, IFederationsRepository federations, CancellationToken ct) =>
                federations.SetMyClubCommunityAsync(request, ct))
            .WithName("SetMyClubCommunity")
            .WithSummary("Elegir la comunidad de la federación de mi club")
            .WithDescription("Solo cuentas de club. Con community a null vuelve a salir sola. Cambia la federación que ven sus equipos y, en las ligas autonómicas sin comunidad conocida, adonde va el acuerdo de un cambio de horario en su campo.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden);

        return app;
    }
}
