using System.ComponentModel;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Trainings;
using Atilen.Domain.Alerts;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Matches;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using Atilen.Domain.Trainings;
using FluentValidation;

namespace Atilen.Application.Squads.Injuries;

public sealed record RecordInjuryCommand(
    Guid SquadId,
    Guid SquadPlayerId,
    [property: Description("Código del tipo (GET /api/squads/injury-types).")]
    string Type,
    [property: Description("Motivo o detalle, opcional (hasta 300 caracteres).")]
    string? Reason,
    DateOnly StartedOn,
    [property: Description("Fecha prevista de vuelta; si no se indica se propone con la duración media del tipo.")]
    DateOnly? ExpectedReturnOn,
    [property: Description("Posible lesión de una crónica que se registra con ella: queda registrada y su aviso, resuelto. Se lesionó en su partido.")]
    Guid? ProposalId = null,
    [property: Description("Partido de liga en que se lesionó (GET /api/squads/{squadId}/injury-occasions).")]
    Guid? MatchId = null,
    [property: Description("Entrenamiento de la plantilla en que se lesionó. Sin partido ni entrenamiento, fue en otro sitio o no se sabe.")]
    Guid? TrainingSessionId = null,
    [property: Description("Sitio del cuerpo (GET /api/squads/body-sites), el que pregunte el tipo; con sitio fijo, si no se precisa, ese.")]
    string? Site = null,
    [property: Description("Lado, si el sitio tiene dos: Left, Right o Both (obligatorio entonces).")]
    BodySide? Side = null,
    [property: Description("Grado, si el tipo lo lleva y se sabe: I, II o III.")]
    InjuryGrade? Grade = null,
    [property: Description("Cómo se produjo, si se sabe: Contact, NonContact u Overuse.")]
    InjuryMechanism? Mechanism = null) : ICommand<IReadOnlyList<InjuryDto>>;

internal sealed class RecordInjuryValidator : AbstractValidator<RecordInjuryCommand>
{
    public RecordInjuryValidator()
    {
        RuleFor(x => x.SquadId).NotEmpty();
        RuleFor(x => x.SquadPlayerId).NotEmpty();
        RuleFor(x => x.Type).NotEmpty().MaximumLength(InjuryTypeDefinition.CodeMaxLength).WithCatalogMessage(ErrorCode.InjuryInvalidType);
        RuleFor(x => x.Site).MaximumLength(BodySite.CodeMaxLength).WithName("Sitio del cuerpo");
        RuleFor(x => x.Reason).MaximumLength(300);
        RuleFor(x => x.ExpectedReturnOn).GreaterThanOrEqualTo(x => x.StartedOn).When(x => x.ExpectedReturnOn.HasValue)
            .WithCatalogMessage(ErrorCode.InjuryDatesInvalid);
    }
}

internal sealed class RecordInjuryHandler(
    ICurrentUser currentUser, ISquadStore squads, ICoachStore coaches, IClubStore clubs, IInjuryStore injuries, IInjuryTypeStore types,
    IInjuryDocumentStore documents, IInjuryProposalStore proposals, IAlertStore alerts, IMatchStore matches, ITeamStore teams, ITrainingStore trainings,
    IUnitOfWork unitOfWork, TimeProvider clock, IBodySiteStore sites)
    : ICommandHandler<RecordInjuryCommand, IReadOnlyList<InjuryDto>>
{
    public async Task<IReadOnlyList<InjuryDto>> Handle(RecordInjuryCommand command, CancellationToken cancellationToken)
    {
        var squad = await Resolvers.SquadForStaffAsync(squads, currentUser, clubs, command.SquadId, clock, cancellationToken);
        var player = squad.ActivePlayers.FirstOrDefault(p => p.Id == command.SquadPlayerId)
            ?? throw new NotFoundException(ErrorCode.SquadPlayerNotFound, command.SquadPlayerId);
        var proposal = command.ProposalId is { } proposalId
            ? await InjuryProposalAccess.PendingOfAsync(squad, proposalId, proposals, cancellationToken)
            : null;
        if (proposal is not null && proposal.SquadPlayerId != player.Id)
            throw new DomainException(ErrorCode.InjuryProposalMismatch);
        // La de la crónica de un partido se hizo en ese partido.
        var matchId = command.MatchId;
        if (proposal is not null)
        {
            if ((command.TrainingSessionId is { } session && session != Guid.Empty) || (matchId is { } match && match != Guid.Empty && match != proposal.MatchId))
                throw new DomainException(ErrorCode.InjuryProposalOccasion);
            matchId = proposal.MatchId;
        }

        InjuryAccess.EnsureNotFuture(command.StartedOn, ErrorCode.InjuryStartInFuture, clock);
        var current = await injuries.GetBySquadAsync(squad.Id, cancellationToken);
        if (current.Any(i => i.IsActive && i.SquadPlayerId == player.Id))
            throw new ConflictException(ErrorCode.InjuryAlreadyActive, player.FullName);

        var type = await InjuryTypeCatalog.ForInjuryAsync(types, command.Type, cancellationToken);
        var expected = command.ExpectedReturnOn ?? (type.AverageDays is { } days ? command.StartedOn.AddDays(days) : null);
        var detail = await BodySiteCatalog.DetailAsync(sites, command.Site, command.Side, command.Grade, command.Mechanism, cancellationToken);

        var editor = await Resolvers.CurrentEditorAsync(currentUser, coaches, clubs, cancellationToken);
        var now = clock.GetUtcNow();
        var occasion = await InjuryOccasions.ResolveAsync(squad, matchId, command.TrainingSessionId, null, matches, teams, trainings, now, cancellationToken);
        var injury = PlayerInjury.Create(
            squad, player, editor, type, command.Reason, command.StartedOn, expected, now, occasion: occasion, detail: detail);
        injuries.Add(injury);
        if (proposal is not null)
        {
            proposal.Register(injury.Id, editor, now);
            await StaffAlerts.ResolveAsync(squad, clubs, alerts, InjuryProposalAccess.KeyFor(proposal.Id), clock, cancellationToken);
        }
        await InjuryOccasions.SyncProposalsAsync(squad, injury, editor, proposals, clubs, alerts, clock, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return await InjuryAccess.ListAsync(squad, injuries, documents, clock, cancellationToken);
    }
}
