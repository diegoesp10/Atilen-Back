using Atilen.Repository.Squads;

namespace Atilen.Api.Endpoints;

// Rutas del grupo /api/squads de SquadEndpoints, que pone la autenticación y la puerta de licencias del equipo.
internal static class SquadRosterEndpoints
{
    public static RouteGroupBuilder MapSquadRosterEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/mine", (ISquadsRepository squads, CancellationToken ct) => squads.ListMineAsync(ct))
            .WithName("ListMySquads")
            .WithSummary("Mis plantillas")
            .WithDescription("Plantillas en cuyo cuerpo técnico vigente está el técnico autenticado (nombramientos del club sin caducar).")
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapGet("/{squadId:guid}", (Guid squadId, ISquadsRepository squads, CancellationToken ct) => squads.GetAsync(squadId, ct))
            .AllowAnonymous()
            .WithName("GetSquad")
            .WithSummary("Detalle de una plantilla")
            .WithDescription("Staff y jugadores. Solo para su club, su cuerpo técnico, sus jugadores vinculados y el administrador (aunque sea pública). Los códigos personales solo se devuelven al club y al cuerpo técnico vigente.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/{squadId:guid}/stamp", (Guid squadId, ISquadsRepository squads, CancellationToken ct) => squads.GetStampAsync(squadId, ct))
            .WithName("GetSquadStamp")
            .WithSummary("Huella de la plantilla, para seguir su página en directo")
            .WithDescription("Muy ligera: solo dice si ha cambiado algo de lo que se ve en la página de la plantilla (una ficha, el cuerpo técnico, la visibilidad o las convocatorias, una lesión o sus informes, las posibles lesiones de las crónicas, un acta interna u oficial de la temporada). Si no coincide con el stamp del detalle que se tiene, se vuelven a pedir la plantilla y lo que cuelga de ella. Para su club, su cuerpo técnico vigente, sus jugadores vinculados y el administrador.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/{squadId:guid}/players", (Guid squadId, SquadPlayerRequest request, ISquadsRepository squads, CancellationToken ct) => squads.AddPlayerAsync(squadId, request, ct))
            .WithName("AddSquadPlayer")
            .WithSummary("Añadir un jugador a la plantilla")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapPut("/{squadId:guid}/players/{squadPlayerId:guid}", (Guid squadId, Guid squadPlayerId, SquadPlayerRequest request, ISquadsRepository squads, CancellationToken ct) => squads.UpdatePlayerAsync(squadId, squadPlayerId, request, ct))
            .WithName("UpdateSquadPlayer")
            .WithSummary("Modificar una ficha de la plantilla")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapDelete("/{squadId:guid}/players/{squadPlayerId:guid}", (Guid squadId, Guid squadPlayerId, ISquadsRepository squads, CancellationToken ct) => squads.RemovePlayerAsync(squadId, squadPlayerId, ct))
            .WithName("RemoveSquadPlayer")
            .WithSummary("Dar de baja una ficha")
            .WithDescription("La ficha pasa a «De baja» (leftPlayers del detalle) con todo lo que hizo antes: actas, asistencia, convocatorias y lesiones. Desde ese día no entra en convocatorias, entrenamientos ni actas nuevas, no se edita, y sus avisos abiertos de entrenamientos y convocatorias se cierran.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapPost("/{squadId:guid}/players/{squadPlayerId:guid}/reinstate", (Guid squadId, Guid squadPlayerId, ISquadsRepository squads, CancellationToken ct) => squads.ReinstatePlayerAsync(squadId, squadPlayerId, ct))
            .WithName("ReinstateSquadPlayer")
            .WithSummary("Reincorporar una ficha dada de baja")
            .WithDescription("Vuelve a la plantilla con su historial y, si tenía la cuenta vinculada, el jugador recupera el acceso. 422 si no estaba de baja o ya hay otra ficha activa de esa persona; 409 si con su cuenta juega ahora en otra plantilla.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapGet("/{squadId:guid}/players/import", (Guid squadId, ISquadsRepository squads, CancellationToken ct) => squads.GetFederationRosterSourceAsync(squadId, ct))
            .WithName("GetSquadFederationRosterSource")
            .WithSummary("De qué federación se traen las fichas de la plantilla")
            .WithDescription("Solo el cuerpo técnico. La comunidad del equipo (la que eligió su club o, si no, la de la provincia de su ficha o la de su liga) y si se pueden traer las fichas de su federación: Available o el motivo (NoSource: la app aún no lee esa federación; PastSeason; NotPublished: la federación no publica esa categoría; TeamNotLinked). No pide nada a la federación.")
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapPost("/{squadId:guid}/players/import/preview", (Guid squadId, ISquadsRepository squads, CancellationToken ct) => squads.PreviewFederationRosterAsync(squadId, ct))
            .WithName("PreviewSquadFederationRoster")
            .WithSummary("Leer las fichas de la federación y ver cuáles faltan")
            .WithDescription("Solo el cuerpo técnico. Lee las fichas de jugadores que publica la federación de la comunidad del equipo (una petición a su web, con sus límites: puede tardar un par de minutos; si se leyó hace menos de una hora, se usa esa) y las compara con la plantilla, sin añadir nada: las que ya están (también con otro nombre, por apellidos), las que están de baja (no se duplican) y las nuevas, con la posición de su ficha publicada si la hay para proponerla. 422 si no se puede importar (el motivo); 503 si la web de la federación no deja consultar ahora (con la hora a partir de la que se puede) o no responde.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapPost("/{squadId:guid}/players/import", (Guid squadId, FederationRosterImportRequest request, ISquadsRepository squads, CancellationToken ct) => squads.ImportFederationRosterAsync(squadId, request, ct))
            .WithName("ImportSquadFederationRoster")
            .WithSummary("Añadir fichas de la federación a la plantilla")
            .WithDescription("Solo el cuerpo técnico. Añade las fichas nuevas elegidas en la vista previa, cada una con su posición (obligatoria) y sin dorsal. Se vuelve a comparar con la plantilla de ese momento y con la página que se acaba de leer: lo que ya está no se repite y quien está de baja no vuelve a entrar (se reincorpora desde «De baja»). 422 con un nombre que no publica la federación para el equipo.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapPut("/{squadId:guid}/visibility", (Guid squadId, SquadVisibilityRequest request, ISquadsRepository squads, CancellationToken ct) => squads.SetVisibilityAsync(squadId, request, ct))
            .WithName("SetSquadVisibility")
            .WithSummary("Cambiar la visibilidad de la plantilla")
            .WithDescription("Solo el club propietario o el primer entrenador vigente (el resto del cuerpo técnico recibe 403, squad.head_coach_only). Lo interno (actas internas, estadísticas y vídeos) solo lo ven el club, el cuerpo técnico y los jugadores vinculados. Private: nadie más puede pedirlo. Public: cualquier cuenta puede solicitar al club el acceso a un partido; nada se ve hasta que el club aprueba y la persona canjea su pase.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapPut("/{squadId:guid}/call-up-size", (Guid squadId, SquadCallUpSizeRequest request, ISquadsRepository squads, CancellationToken ct) => squads.SetCallUpSizeAsync(squadId, request, ct))
            .WithName("SetSquadCallUpSize")
            .WithSummary("Fijar a cuántos se convoca")
            .WithDescription("Con un número (de 7 a 30), todas las convocatorias son de ese número exacto: no se puede marcar a más y, si se envía con menos, el cuerpo técnico y el club reciben un aviso de que faltan jugadores por convocar. Sin número (null), se pregunta en cada convocatoria.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapPost("/{squadId:guid}/players/{squadPlayerId:guid}/invite-code", (Guid squadId, Guid squadPlayerId, ISquadsRepository squads, CancellationToken ct) => squads.GeneratePlayerInviteCodeAsync(squadId, squadPlayerId, ct))
            .WithName("GeneratePlayerInviteCode")
            .WithSummary("Generar un código personal para un jugador")
            .WithDescription("Solo el cuerpo técnico vigente (el club consulta la plantilla, pero no da códigos). La ficha debe estar activa y sin vincular. El código es de un solo uso, exige el mismo nombre y apellidos e invalida el anterior de ese jugador.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        return group;
    }
}
