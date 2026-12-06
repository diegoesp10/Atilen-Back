using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Competitions;
using Atilen.Domain.Players;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using Atilen.Domain.Common.Errors;

namespace Atilen.Application.Squads.GetSquad;

public sealed record GetSquadQuery(Guid SquadId) : IQuery<SquadDetailDto>;

public sealed record SquadStampDto(
    [property: System.ComponentModel.Description("La misma huella que trae el detalle de la plantilla (stamp) mientras no cambie nada de lo que se ve en su página.")]
    string Stamp);

// Lo que pregunta cada pocos segundos la página de la plantilla, para ponerse al día cuando otro cambia una ficha, una
// lesión o un acta.
public sealed record GetSquadStampQuery(Guid SquadId) : IQuery<SquadStampDto>;

internal sealed class GetSquadHandler(
    ICurrentUser currentUser,
    ISquadStore squads,
    ICoachStore coaches,
    IPlayerStore players,
    ITeamStore teams,
    ICompetitionStore competitions,
    IInjuryStore injuries,
    IClubStore clubs,
    TimeProvider clock) : IQueryHandler<GetSquadQuery, SquadDetailDto>
{
    public async Task<SquadDetailDto> Handle(GetSquadQuery query, CancellationToken cancellationToken)
    {
        var squad = await squads.GetByIdAsync(query.SquadId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.SquadNotFound, query.SquadId);

        await SquadAccess.EnsureCanViewAsync(squad, currentUser, clock, clubs, cancellationToken);

        return await SquadMapper.ToDetailAsync(squad, currentUser, clock, squads, coaches, players, teams, competitions, injuries, clubs, cancellationToken);
    }
}

// Solo la huella, con proyecciones: el permiso (el que ya leyó la puerta de licencia) y lo que cambia la página. Quien no
// ve la plantilla tampoco ve esto.
internal sealed class GetSquadStampHandler(ICurrentUser currentUser, ISquadStore squads, TimeProvider clock)
    : IQueryHandler<GetSquadStampQuery, SquadStampDto>
{
    public async Task<SquadStampDto> Handle(GetSquadStampQuery query, CancellationToken cancellationToken)
    {
        var access = await SquadAccess.InsiderAccessAsync(squads, currentUser, query.SquadId, clock, cancellationToken);
        var row = await squads.GetStampRowAsync(access.Id, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.SquadNotFound, query.SquadId);
        return new SquadStampDto(SquadStamp.Of(row, SquadAccess.Today(clock)));
    }
}
