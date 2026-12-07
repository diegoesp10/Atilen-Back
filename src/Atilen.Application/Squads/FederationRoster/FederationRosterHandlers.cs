using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Competitions;
using Atilen.Domain.Players;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;

namespace Atilen.Application.Squads.FederationRoster;

internal sealed class GetFederationRosterSourceHandler(FederationRosterTargets targets)
    : IQueryHandler<GetFederationRosterSourceQuery, FederationRosterSourceDto>
{
    public async Task<FederationRosterSourceDto> Handle(GetFederationRosterSourceQuery query, CancellationToken cancellationToken) =>
        (await targets.ForSquadAsync(query.SquadId, cancellationToken)).ToDto();
}

// Lee las fichas de la federación (puede tardar: va con los límites de su web) y dice cuáles faltan, sin añadir nada.
internal sealed class PreviewFederationRosterHandler(FederationRosterTargets targets, ITeamStore teams)
    : IQueryHandler<PreviewFederationRosterQuery, FederationRosterPreviewDto>
{
    // Pulsar otra vez al rato no vuelve a pedir la página a la federación.
    internal static readonly TimeSpan MaxAge = TimeSpan.FromHours(1);

    public async Task<FederationRosterPreviewDto> Handle(PreviewFederationRosterQuery query, CancellationToken cancellationToken)
    {
        var target = await targets.ForSquadAsync(query.SquadId, cancellationToken);
        var published = await targets.ReadPlayersAsync(target, MaxAge, cancellationToken);
        var roster = await teams.GetRosterAsync(target.Team.Id, target.Squad.SeasonId, cancellationToken);
        var comparison = FederationRosterComparison.Compare(published, target.Squad.Players, roster);

        return new FederationRosterPreviewDto(
            target.Community,
            target.CommunityName,
            comparison.Published,
            comparison.AlreadyIn,
            comparison.New
                .OrderBy(c => c.FullName, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("es-ES"), ignoreCase: true))
                .Select(c => new FederationNewPlayerDto(c.FullName, c.SuggestedPosition, c.PossibleMatch, c.GivenNameOnly))
                .ToList(),
            comparison.Left.Select(p => new FederationLeftPlayerDto(p.Id, p.FullName)).ToList(),
            comparison.Unclear.Select(u => new FederationUnclearPlayerDto(u.FullName, u.Player.Id, u.Player.FullName)).ToList());
    }
}

// Añade las fichas nuevas que eligió el cuerpo técnico, cada una con su posición y sin dorsal. Se vuelve a comparar con
// la plantilla de ahora (con la página que se acaba de leer, sin pedirla otra vez): lo que otro añadió entretanto no se
// repite y quien está de baja no vuelve a entrar. Solo valen nombres de la federación.
internal sealed class ImportFederationRosterHandler(
    FederationRosterTargets targets,
    ICurrentUser currentUser,
    ISquadStore squads,
    ICoachStore coaches,
    IPlayerStore players,
    ITeamStore teams,
    ICompetitionStore competitions,
    IInjuryStore injuries,
    IClubStore clubs,
    Injuries.InjuryCarryOver carryOver,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<ImportFederationRosterCommand, SquadDetailDto>
{
    internal static readonly TimeSpan MaxAge = TimeSpan.FromDays(1);

    public async Task<SquadDetailDto> Handle(ImportFederationRosterCommand command, CancellationToken cancellationToken)
    {
        var target = await targets.ForSquadAsync(command.SquadId, cancellationToken);
        var published = await targets.ReadPlayersAsync(target, MaxAge, cancellationToken);
        var squad = target.Squad;
        var roster = await teams.GetRosterAsync(target.Team.Id, squad.SeasonId, cancellationToken);
        var candidates = FederationRosterComparison.Compare(published, squad.Players, roster).New.ToDictionary(c => c.NormalizedName);
        var listed = published.Select(raw => NameNormalizer.Normalize(PersonName.DisplayFromSheet(raw))).ToHashSet();

        var now = clock.GetUtcNow();
        foreach (var choice in command.Players)
        {
            var normalized = NameNormalizer.Normalize(choice.FullName);
            if (candidates.Remove(normalized, out var candidate))
                squad.AddFederationPlayer(candidate.FullName, choice.Position!.Value, candidate.RosterEntryId, now);
            else if (!listed.Contains(normalized))
                throw new DomainException(ErrorCode.FederationRosterNotListed, choice.FullName.Trim());
        }

        // Si alguno viene de la temporada anterior del club con una lesión abierta, la trae.
        await carryOver.IntoAsync(squad, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return await SquadMapper.ToDetailAsync(squad, currentUser, clock, squads, coaches, players, teams, competitions, injuries, clubs, cancellationToken);
    }
}
