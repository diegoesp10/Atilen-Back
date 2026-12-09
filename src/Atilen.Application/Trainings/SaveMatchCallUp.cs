using System.ComponentModel;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Grounds;
using Atilen.Application.Squads.Injuries;
using Atilen.Application.Squads.Suspensions;
using Atilen.Domain.Alerts;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Grounds;
using Atilen.Domain.Matches;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using Atilen.Domain.Trainings;
using FluentValidation;

namespace Atilen.Application.Trainings;

public sealed record SaveMatchCallUpCommand(
    Guid SquadId,
    Guid MatchId,
    IReadOnlyList<Guid> CalledSquadPlayerIds,
    DateTimeOffset? MeetAt,
    [property: Description("Campo de la liga donde se cita (GET /api/squads/{squadId}/grounds). Con él se ignora meetPlace.")]
    Guid? MeetGroundId,
    [property: Description("Otro sitio escrito a mano (obras, campo alternativo…), solo si no se elige un campo de la liga.")]
    string? MeetPlace,
    string? Notes,
    [property: Description("true: se publica (o se vuelve a publicar) y se avisa a la plantilla; false: se guarda como borrador si aún no estaba publicada.")]
    bool Publish,
    [property: Description("A cuántos se convoca. Si la plantilla tiene un número fijo, manda ese; si no, hay que decirlo (o vale el que ya tenía la convocatoria).")]
    int? Size = null) : ICommand<MatchCallUpDto>;

internal sealed class SaveMatchCallUpValidator : AbstractValidator<SaveMatchCallUpCommand>
{
    public SaveMatchCallUpValidator()
    {
        RuleFor(x => x.SquadId).NotEmpty();
        RuleFor(x => x.MatchId).NotEmpty();
        RuleFor(x => x.CalledSquadPlayerIds).NotNull();
        RuleFor(x => x.MeetPlace).MaximumLength(150);
        RuleFor(x => x.Notes).MaximumLength(1000);
        RuleFor(x => x.Size!.Value).InclusiveBetween(Squad.MinCallUpSize, Squad.MaxCallUpSize).When(x => x.Size.HasValue)
            .WithCatalogMessage(ErrorCode.CallUpSizeInvalid, Squad.MinCallUpSize, Squad.MaxCallUpSize);
    }
}

internal sealed class SaveMatchCallUpHandler(
    ICurrentUser currentUser, ISquadStore squads, ICoachStore coaches, IClubStore clubs, IMatchStore matches, ITeamStore teams, ICallUpStore callUps,
    IGroundStore grounds, IAlertStore alerts, IUnitOfWork unitOfWork, IInjuryStore injuries, SuspensionReader suspensions, TimeProvider clock)
    : ICommandHandler<SaveMatchCallUpCommand, MatchCallUpDto>
{
    public async Task<MatchCallUpDto> Handle(SaveMatchCallUpCommand command, CancellationToken cancellationToken)
    {
        var squad = await Resolvers.SquadForStaffAsync(squads, currentUser, clubs, command.SquadId, clock, cancellationToken);
        var match = await CallUps.MatchOfSquadAsync(squad, command.MatchId, matches, cancellationToken);
        var now = clock.GetUtcNow();

        var callUp = await callUps.GetByMatchAsync(squad.Id, match.Id, cancellationToken);
        if (callUp is null)
        {
            var editor = await Resolvers.CurrentEditorAsync(currentUser, coaches, clubs, cancellationToken);
            callUp = MatchCallUp.Draft(squad, match, editor, now);
            callUps.Add(callUp);
        }
        else if (match.KickoffAt <= now)
        {
            throw new DomainException(ErrorCode.CallUpMatchStarted);
        }

        var active = squad.ActivePlayers.Select(p => p.Id).ToHashSet();
        foreach (var id in command.CalledSquadPlayerIds)
            if (!active.Contains(id)) throw new NotFoundException(ErrorCode.SquadPlayerNotFound, id);

        // Un lesionado el día del partido no puede ir convocado.
        var calendar = new InjuryCalendar(await injuries.GetBySquadAsync(squad.Id, cancellationToken));
        var matchDay = CallUps.DayOf(match.KickoffAt);
        foreach (var id in command.CalledSquadPlayerIds.Distinct())
            if (calendar.On(id, matchDay, match.Id) is not null)
                throw new DomainException(ErrorCode.CallUpPlayerInjured, squad.Players.First(p => p.Id == id).FullName);

        // Ni un sancionado: la 5.ª amarilla o una expulsión en un partido anterior le dejan fuera de este.
        var teamSeason = await matches.GetTeamMatchesAsync(squad.SeasonId, squad.TeamId, cancellationToken);
        var sanctions = await suspensions.LoadAsync(squad, teamSeason, cancellationToken);
        foreach (var id in command.CalledSquadPlayerIds.Distinct())
            if (sanctions.On(id, match.Id) is { } suspension)
                throw new DomainException(ErrorCode.CallUpPlayerSuspended, squad.Players.First(p => p.Id == id).FullName, SuspensionReader.ReasonInSentence(suspension));

        // Solo los campos de la liga de la plantilla (los de sus partidos de la temporada); otro sitio va escrito a mano.
        var season = await SeasonGrounds.LoadAsync(grounds, squad.SeasonId, cancellationToken);
        Ground? meetGround = null;
        if (command.MeetGroundId is { } groundId && groundId != Guid.Empty)
            meetGround = season.Find(groundId) ?? throw new NotFoundException(ErrorCode.GroundNotFound, groundId);

        var changed = callUp.Arrange(squad, command.Size, command.CalledSquadPlayerIds.ToHashSet(), command.MeetAt, meetGround?.Id, command.MeetPlace, command.Notes, now);
        var dto = await CallUps.MatchDtoAsync(match, teams, cancellationToken);

        if (command.Publish || callUp.IsPublished)
        {
            var firstTime = !callUp.IsPublished;
            callUp.Publish(now);
            // La primera vez se avisa a toda la plantilla; después, solo a quien le cambia la convocatoria.
            var toNotify = firstTime ? callUp.Entries.Where(e => active.Contains(e.SquadPlayerId)) : changed.Where(e => active.Contains(e.SquadPlayerId));
            await CallUps.NotifyPlayersAsync(callUp, squad, dto, CallUps.PlaceOf(callUp, meetGround), toNotify, alerts, clock, cancellationToken);
            await CallUps.SyncShortfallAsync(callUp, squad, dto, clubs, alerts, clock, cancellationToken);
            // Enviada: el recordatorio de que estaba por enviar deja de tener sentido ya, sin esperar al trabajo.
            if (firstTime)
                await StaffAlerts.ResolveAsync(squad, clubs, alerts, CallUpReminders.KeyPrefix(squad.Id, match.Id), clock, cancellationToken);
        }
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return await CallUps.DetailAsync(callUp, squad, match, dto, true, TrainingAccess.ViewerEntry(squad, currentUser), now, grounds, teams,
            await InjuryView.LoadAsync(squad, currentUser, clock, clubs, injuries, cancellationToken), sanctions, cancellationToken,
            isNext: CallUps.NextToCallUp(teamSeason, now)?.Id == match.Id);
    }
}
