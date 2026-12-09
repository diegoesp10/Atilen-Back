using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Matches;
using Atilen.Domain.Squads;
using Atilen.Domain.Trainings;

namespace Atilen.Application.Trainings;

// Lo que pregunta cada pocos segundos la página de la convocatoria abierta, para ponerse al día cuando alguien firma.
public sealed record GetMatchCallUpStampQuery(Guid SquadId, Guid MatchId) : IQuery<CallUpStampDto>;

// Solo la huella: ni lesiones, ni sanciones, ni campos. Quien no ve la plantilla tampoco ve esto. Se pregunta cada pocos
// segundos por pestaña, así que todo va con proyecciones: el permiso (el que ya leyó la puerta de licencia), el partido
// y las líneas de la convocatoria.
internal sealed class GetMatchCallUpStampHandler(
    ICurrentUser currentUser, ISquadStore squads, IMatchStore matches, ICallUpStore callUps, TimeProvider clock)
    : IQueryHandler<GetMatchCallUpStampQuery, CallUpStampDto>
{
    public async Task<CallUpStampDto> Handle(GetMatchCallUpStampQuery query, CancellationToken cancellationToken)
    {
        var access = await SquadAccess.InsiderAccessAsync(squads, currentUser, query.SquadId, clock, cancellationToken);
        var match = await matches.GetByIdAsync(query.MatchId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.MatchNotFound, query.MatchId);
        if (match.SeasonId != access.SeasonId || !match.Involves(access.TeamId))
            throw new ConflictException(ErrorCode.CallUpMatchNotOfSquad);

        var row = await callUps.GetStampRowAsync(access.Id, match.Id, cancellationToken);
        return new CallUpStampDto(CallUpStamp.Of(row, match.KickoffAt <= clock.GetUtcNow()));
    }
}
