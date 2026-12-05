using System.ComponentModel;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Federations;
using Atilen.Domain.Federations;

namespace Atilen.Repository.Federations;

public interface IFederationsRepository
{
    Task<FederationsDto> ListAsync(CancellationToken cancellationToken = default);
    Task<FederationsDto> SetNationalAsync(FederationRequest request, CancellationToken cancellationToken = default);
    Task<FederationsDto> SetCommunityAsync(Community community, FederationRequest request, CancellationToken cancellationToken = default);
    Task<TeamFederationsDto> GetForTeamAsync(Guid teamId, CancellationToken cancellationToken = default);
    Task<ClubFederationsDto> GetMyClubAsync(CancellationToken cancellationToken = default);
    Task<ClubFederationsDto> SetMyClubCommunityAsync(ClubCommunityRequest request, CancellationToken cancellationToken = default);
}

public sealed record FederationRequest(
    [property: Description("El correo de la federación al que la app manda los cambios de horario acordados de sus ligas; vacío lo quita.")]
    string? Email,
    [property: Description("A la atención de quién va el correo («Comité de Competición…»), opcional.")]
    string? Attention);

public sealed record ClubCommunityRequest(
    [property: Description("La comunidad autónoma de la federación del club (Asturias, Madrid, PaisVasco…); null para que salga sola por la provincia o la liga de sus equipos.")]
    Community? Community);

internal sealed class FederationsRepository(
    IQueryHandler<ListFederationsQuery, FederationsDto> list,
    ICommandHandler<SetFederationCommand, FederationsDto> set,
    IQueryHandler<GetTeamFederationsQuery, TeamFederationsDto> team,
    IQueryHandler<GetMyClubFederationsQuery, ClubFederationsDto> club,
    ICommandHandler<SetMyClubCommunityCommand, ClubFederationsDto> setClub) : IFederationsRepository
{
    public Task<FederationsDto> ListAsync(CancellationToken cancellationToken = default) =>
        list.Handle(new ListFederationsQuery(), cancellationToken);

    public Task<FederationsDto> SetNationalAsync(FederationRequest request, CancellationToken cancellationToken = default) =>
        set.Handle(new SetFederationCommand(null, request.Email, request.Attention), cancellationToken);

    public Task<FederationsDto> SetCommunityAsync(Community community, FederationRequest request, CancellationToken cancellationToken = default) =>
        set.Handle(new SetFederationCommand(community, request.Email, request.Attention), cancellationToken);

    public Task<TeamFederationsDto> GetForTeamAsync(Guid teamId, CancellationToken cancellationToken = default) =>
        team.Handle(new GetTeamFederationsQuery(teamId), cancellationToken);

    public Task<ClubFederationsDto> GetMyClubAsync(CancellationToken cancellationToken = default) =>
        club.Handle(new GetMyClubFederationsQuery(), cancellationToken);

    public Task<ClubFederationsDto> SetMyClubCommunityAsync(ClubCommunityRequest request, CancellationToken cancellationToken = default) =>
        setClub.Handle(new SetMyClubCommunityCommand(request.Community), cancellationToken);
}
