using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Federations;
using Atilen.Domain.Teams;

namespace Atilen.Application.Federations;

internal sealed class ListFederationsHandler(FederationDirectory directory) : IQueryHandler<ListFederationsQuery, FederationsDto>
{
    public Task<FederationsDto> Handle(ListFederationsQuery query, CancellationToken cancellationToken) => directory.AllAsync(cancellationToken);
}

// Solo el administrador (el grupo /api/admin lo exige). Sin correo, la federación se queda sin él: los clubes imprimen el acuerdo.
internal sealed class SetFederationHandler(FederationDirectory directory, IFederationContactStore contacts, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<SetFederationCommand, FederationsDto>
{
    public async Task<FederationsDto> Handle(SetFederationCommand command, CancellationToken cancellationToken)
    {
        if (command.Community is { } community && !Communities.IsDefined(community))
            throw new NotFoundException(ErrorCode.FederationCommunityNotFound);

        var existing = await contacts.GetAsync(command.Community, cancellationToken);
        if (string.IsNullOrWhiteSpace(command.Email))
        {
            if (existing is not null) contacts.Remove(existing);
        }
        else if (existing is null) contacts.Add(FederationContact.Create(command.Community, command.Email, command.Attention, clock.GetUtcNow()));
        else existing.Update(command.Email, command.Attention, clock.GetUtcNow());

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await directory.AllAsync(cancellationToken);
    }
}

// Los correos de las federaciones son públicos (los publica cada federación): cualquier cuenta puede leer los de un equipo.
internal sealed class GetTeamFederationsHandler(ICurrentUser currentUser, ITeamStore teams, FederationDirectory directory)
    : IQueryHandler<GetTeamFederationsQuery, TeamFederationsDto>
{
    public async Task<TeamFederationsDto> Handle(GetTeamFederationsQuery query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated) throw new UnauthenticatedException();
        var team = await teams.GetByIdAsync(query.TeamId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.TeamNotFound, query.TeamId);
        return await directory.ForTeamAsync(team, cancellationToken);
    }
}

internal sealed class GetMyClubFederationsHandler(ICurrentUser currentUser, IClubStore clubs, FederationDirectory directory)
    : IQueryHandler<GetMyClubFederationsQuery, ClubFederationsDto>
{
    public async Task<ClubFederationsDto> Handle(GetMyClubFederationsQuery query, CancellationToken cancellationToken) =>
        await ClubFederations.OfAsync(await Resolvers.CurrentClubAsync(currentUser, clubs, cancellationToken), directory, cancellationToken);
}

// Solo la cuenta del club: elegir la comunidad de su federación, o null para que salga sola.
internal sealed class SetMyClubCommunityHandler(ICurrentUser currentUser, IClubStore clubs, FederationDirectory directory, IUnitOfWork unitOfWork)
    : ICommandHandler<SetMyClubCommunityCommand, ClubFederationsDto>
{
    public async Task<ClubFederationsDto> Handle(SetMyClubCommunityCommand command, CancellationToken cancellationToken)
    {
        var club = await Resolvers.CurrentClubAsync(currentUser, clubs, cancellationToken);
        club.SetCommunity(command.Community);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await ClubFederations.OfAsync(club, directory, cancellationToken);
    }
}

internal static class ClubFederations
{
    public static async Task<ClubFederationsDto> OfAsync(Club club, FederationDirectory directory, CancellationToken cancellationToken)
    {
        var detected = await directory.DetectForClubAsync(club, cancellationToken);
        var community = club.Community ?? detected.Community;
        return new ClubFederationsDto(
            community, club.Community, detected.Community, detected.Source,
            await directory.FederationAsync(null, cancellationToken),
            await directory.FederationAsync(community, cancellationToken),
            FederationDirectory.CommunityList);
    }
}
