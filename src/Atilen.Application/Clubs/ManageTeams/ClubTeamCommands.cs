using System.ComponentModel;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Audit;
using Atilen.Application.Auth;
using Atilen.Application.Clubs.Catalog;
using Atilen.Application.Common;
using Atilen.Application.Licensing;
using Atilen.Application.Videos;
using Atilen.Domain.Audit;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using FluentValidation;

namespace Atilen.Application.Clubs.ManageTeams;

public sealed record ClubTeamsChangeDto(
    ClubDto Club,
    [property: Description("Lo que se ha cobrado al momento por el equipo añadido: su parte hasta la renovación de la licencia, con el método de pago guardado. 0 al quitarlo, si es el que lleva la licencia, sin la licencia contratada o mientras dura la prueba (entra en el primer cobro).")]
    int ChargedNowCents);

public sealed record AddClubTeamCommand(
    [property: Description("Id de un filial del club sin vincular (availableFilials de GET /api/clubs/me).")]
    Guid TeamId) : ICommand<ClubTeamsChangeDto>;

internal sealed class AddClubTeamValidator : AbstractValidator<AddClubTeamCommand>
{
    public AddClubTeamValidator() => RuleFor(x => x.TeamId).NotEmpty();
}

// La licencia es del club y cubre su primer equipo y sus filiales: solo se vinculan equipos del mismo club del
// catálogo (los que se agrupan con él por el nombre), nunca otro club. Uno va con la licencia y cada uno de más se paga
// aparte: con la licencia contratada y un periodo pagado, se cobra al momento su parte hasta la renovación.
internal sealed class AddClubTeamHandler(
    ICurrentUser currentUser,
    AccountStores stores,
    ILicenseGate gate,
    ClubLicenseBilling billing,
    IAuditLog audit,
    IUnitOfWork unitOfWork) : ICommandHandler<AddClubTeamCommand, ClubTeamsChangeDto>
{
    public async Task<ClubTeamsChangeDto> Handle(AddClubTeamCommand command, CancellationToken cancellationToken)
    {
        var club = await Resolvers.CurrentClubAsync(currentUser, stores.Clubs, cancellationToken);

        var team = await stores.Teams.GetByIdAsync(command.TeamId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.TeamNotFound, command.TeamId);

        var entry = ClubCatalog.ForClub(await ClubCatalog.LoadAsync(stores, cancellationToken), club);
        if (entry is null || entry.Teams.All(t => t.Team.Id != team.Id))
            throw new DomainException(ErrorCode.ClubTeamNotFilial, team.Name, club.Name);

        if (await stores.Clubs.GetByTeamAsync(command.TeamId, cancellationToken) is { } owner && owner.Id != club.Id)
            throw new ConflictException(ErrorCode.ClubTeamLinkedElsewhere);

        club.AddTeam(command.TeamId, stores.Clock.GetUtcNow());
        await ClosedSquadReopening.ReopenAsync(stores.Squads, [command.TeamId], stores.Clock.GetUtcNow(), cancellationToken);
        var charged = await billing.SyncClubTeamsAsync(club, await gate.EnsureForClubAsync(club, cancellationToken), cancellationToken);
        await audit.RecordAsync(
            AuditAction.ClubTeamAdded, $"{team.Name} pasa a llevarse desde el club{await billing.ChargedNowTextAsync(charged, cancellationToken)}", club.Id,
            $"Equipo {team.Id}", cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new ClubTeamsChangeDto(await ClubMapper.ToDtoAsync(club, stores, cancellationToken, withFilials: true), charged);
    }
}

public sealed record RemoveClubTeamCommand(Guid TeamId) : ICommand<ClubTeamsChangeDto>;

internal sealed class RemoveClubTeamValidator : AbstractValidator<RemoveClubTeamCommand>
{
    public RemoveClubTeamValidator() => RuleFor(x => x.TeamId).NotEmpty();
}

// El equipo deja de pagarse en la renovación, y con él sus ampliaciones de espacio; sus avisos de espacio se resuelven.
internal sealed class RemoveClubTeamHandler(
    ICurrentUser currentUser,
    AccountStores stores,
    ILicenseGate gate,
    ClubLicenseBilling billing,
    VideoStorageAlerts storageAlerts,
    IAuditLog audit,
    IUnitOfWork unitOfWork) : ICommandHandler<RemoveClubTeamCommand, ClubTeamsChangeDto>
{
    public async Task<ClubTeamsChangeDto> Handle(RemoveClubTeamCommand command, CancellationToken cancellationToken)
    {
        var club = await Resolvers.CurrentClubAsync(currentUser, stores.Clubs, cancellationToken);

        club.RemoveTeam(command.TeamId);
        var license = await gate.EnsureForClubAsync(club, cancellationToken);
        var charged = await billing.SyncClubTeamsAsync(club, license, cancellationToken);
        await storageAlerts.SyncAsync(club, license, cancellationToken);
        var team = (await stores.Teams.GetByIdAsync(command.TeamId, cancellationToken))?.Name ?? "Un equipo";
        await audit.RecordAsync(
            AuditAction.ClubTeamRemoved, $"{team} deja de llevarse desde el club; no se paga en la renovación", club.Id, $"Equipo {command.TeamId}", cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new ClubTeamsChangeDto(await ClubMapper.ToDtoAsync(club, stores, cancellationToken, withFilials: true), charged);
    }
}
