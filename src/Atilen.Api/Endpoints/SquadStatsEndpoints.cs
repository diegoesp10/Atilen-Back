using Atilen.Repository.Squads;
using Microsoft.AspNetCore.Mvc;

namespace Atilen.Api.Endpoints;

// Rutas del grupo /api/squads de SquadEndpoints, que pone la autenticación y la puerta de licencias del equipo.
internal static class SquadStatsEndpoints
{
    public static RouteGroupBuilder MapSquadStatsEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/{squadId:guid}/season-table", (Guid squadId, ISquadsRepository squads, CancellationToken ct) => squads.GetSeasonTableAsync(squadId, ct))
            .WithName("GetSquadSeasonTable")
            .WithSummary("Temporada de cada jugador (tabla de la plantilla)")
            .WithDescription("Partidos, titularidades, minutos, goles, asistencias, tarjetas, faltas y nota media de cada ficha activa. Por partido cuenta el acta interna si existe y, si no, el acta oficial descargada de la federación (sin asistencias ni faltas). Indica cuántos partidos salen de cada fuente. A quien es de la plantilla le dice además quién sigue lesionado; el detalle de la lesión, solo al club, al cuerpo técnico, al administrador y al propio jugador.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/{squadId:guid}/discipline", (Guid squadId, ISquadsRepository squads, CancellationToken ct) => squads.GetDisciplineAsync(squadId, ct))
            .WithName("GetSquadDiscipline")
            .WithSummary("Apercibidos y sancionados para el próximo partido")
            .WithDescription("Cómo llega cada uno al próximo partido de liga del equipo: los jugadores apercibidos (cuatro amarillas del ciclo de cinco) o sancionados (5.ª amarilla, expulsión o lo que publique el comité de competición), con el motivo, y el cuerpo técnico de la plantilla que figura en las actas oficiales con sus tarjetas de la temporada, apercibido o sancionado igual (también con las inhabilitaciones por días del comité). Se calcula al leer con las actas oficiales cerradas (y, para los jugadores, las internas mientras no llega la oficial). Misma visibilidad que la plantilla.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/{squadId:guid}/stats", (Guid squadId, ISquadsRepository squads, CancellationToken ct) => squads.GetStatsAsync(squadId, ct))
            .AllowAnonymous()
            .WithName("GetSquadStats")
            .WithSummary("Estadísticas de la plantilla")
            .WithDescription("Totales de temporada de cada jugador (minutos, goles, asistencias, nota media, por 90'...) y su impacto en los resultados del equipo. Misma visibilidad que la plantilla.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/{squadId:guid}/team-stats", (Guid squadId, ISquadsRepository squads, CancellationToken ct) => squads.GetTeamStatsAsync(squadId, ct))
            .AllowAnonymous()
            .WithName("GetSquadTeamStats")
            .WithSummary("Datos del equipo en la temporada")
            .WithDescription("Partido a partido y en media: posesión, córners, tiros, fueras de juego, faltas y goles a balón parado que ha apuntado el cuerpo técnico; cada partido dice si es la ida o la vuelta contra ese rival. Misma visibilidad que la plantilla.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/{squadId:guid}/players/{squadPlayerId:guid}/profile", (Guid squadId, Guid squadPlayerId, ISquadsRepository squads, CancellationToken ct) => squads.GetPlayerProfileAsync(squadId, squadPlayerId, ct))
            .AllowAnonymous()
            .WithName("GetSquadPlayerProfile")
            .WithSummary("Ficha de un jugador para gráficos")
            .WithDescription("Todos los partidos disputados por el equipo con la línea del acta del jugador (si jugó) y el desglose de su nota (ataque, creación, defensa, portería, disciplina, resultado), su perfil por 90' y la media y el máximo de la plantilla en cada eje (jugadores con 90' o más) para escalar el radar. Misma visibilidad que la plantilla.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/{squadId:guid}/players/{squadPlayerId:guid}/league",
                (Guid squadId, Guid squadPlayerId, [FromQuery(Name = "as")] Atilen.Domain.Players.Position? comparedAs, ISquadsRepository squads, CancellationToken ct) =>
                    squads.GetLeagueComparisonAsync(squadId, squadPlayerId, comparedAs, ct))
            .AllowAnonymous()
            .WithName("GetSquadPlayerLeagueComparison")
            .WithSummary("El jugador frente a los de su puesto en la liga")
            .WithDescription("Las cifras de su puesto por 90' (además del acierto en el pase, los goles encajados del portero, la nota media y los minutos) con la media, el mejor, su percentil y su puesto entre los jugadores de ese puesto con 90' o más de su plantilla y de las plantillas de la liga abiertas a solicitudes; de esas otras plantillas solo cuentan sus cifras agregadas. as: compararlo con otro puesto (Goalkeeper, Defender, Midfielder, Forward). Peers: con quién compararlo uno a uno, sus compañeros del puesto y, de las plantillas abiertas a solicitudes, los que han hecho público su perfil. Misma visibilidad que la ficha del jugador en la plantilla.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/{squadId:guid}/timeline", (Guid squadId, ISquadsRepository squads, CancellationToken ct) => squads.GetTimelineAsync(squadId, ct))
            .AllowAnonymous()
            .WithName("GetSquadTimeline")
            .WithSummary("Evolución del equipo")
            .WithDescription("Partidos disputados en orden cronológico con goles a favor y en contra, resultado, puntos acumulados y, si hay acta, nota media, jugadores utilizados y mejor nota. Misma visibilidad que la plantilla.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return group;
    }
}
