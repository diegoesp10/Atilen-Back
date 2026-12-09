using System.ComponentModel;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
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

public sealed record UpdateInjuryCommand(
    Guid SquadId,
    Guid InjuryId,
    string Type,
    string? Reason,
    DateOnly StartedOn,
    DateOnly? ExpectedReturnOn,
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

internal sealed class UpdateInjuryValidator : AbstractValidator<UpdateInjuryCommand>
{
    public UpdateInjuryValidator()
    {
        RuleFor(x => x.SquadId).NotEmpty();
        RuleFor(x => x.InjuryId).NotEmpty();
        RuleFor(x => x.Type).NotEmpty().MaximumLength(InjuryTypeDefinition.CodeMaxLength).WithCatalogMessage(ErrorCode.InjuryInvalidType);
        RuleFor(x => x.Site).MaximumLength(BodySite.CodeMaxLength).WithName("Sitio del cuerpo");
        RuleFor(x => x.Reason).MaximumLength(300);
        RuleFor(x => x.ExpectedReturnOn).GreaterThanOrEqualTo(x => x.StartedOn).When(x => x.ExpectedReturnOn.HasValue)
            .WithCatalogMessage(ErrorCode.InjuryDatesInvalid);
    }
}

internal sealed class UpdateInjuryHandler(
    ICurrentUser currentUser, ISquadStore squads, ICoachStore coaches, IClubStore clubs, IInjuryStore injuries, IInjuryTypeStore types,
    IInjuryDocumentStore documents, IInjuryProposalStore proposals, IAlertStore alerts, IMatchStore matches, ITeamStore teams, ITrainingStore trainings,
    IUnitOfWork unitOfWork, TimeProvider clock, IBodySiteStore sites)
    : ICommandHandler<UpdateInjuryCommand, IReadOnlyList<InjuryDto>>
{
    public async Task<IReadOnlyList<InjuryDto>> Handle(UpdateInjuryCommand command, CancellationToken cancellationToken)
    {
        var squad = await Resolvers.SquadForStaffAsync(squads, currentUser, clubs, command.SquadId, clock, cancellationToken);
        var injury = await InjuryAccess.InjuryOfAsync(squad, command.InjuryId, injuries, cancellationToken);
        InjuryAccess.EnsurePlayerInSquad(squad, injury);
        injury.EnsureNotContinued();
        InjuryAccess.EnsureNotFuture(command.StartedOn, ErrorCode.InjuryStartInFuture, clock);

        // Una recaída no puede empezar antes del alta de la lesión de la que viene.
        if (injury.RelapseOfInjuryId is { } previousId
            && await injuries.GetByIdAsync(previousId, cancellationToken) is { ReturnedOn: { } previousReturn }
            && command.StartedOn < previousReturn)
            throw new DomainException(ErrorCode.InjuryRelapseBeforeReturn);

        var type = await InjuryTypeCatalog.ForInjuryAsync(types, command.Type, cancellationToken);
        var detail = await BodySiteCatalog.DetailAsync(sites, command.Site, command.Side, command.Grade, command.Mechanism, cancellationToken);
        var now = clock.GetUtcNow();
        var occasion = await InjuryOccasions.ResolveAsync(
            squad, command.MatchId, command.TrainingSessionId, injury.Occasion, matches, teams, trainings, now, cancellationToken);
        injury.Update(type, command.Reason, command.StartedOn, command.ExpectedReturnOn, now, occasion, detail);
        var editor = await Resolvers.CurrentEditorAsync(currentUser, coaches, clubs, cancellationToken);
        await InjuryOccasions.SyncProposalsAsync(squad, injury, editor, proposals, clubs, alerts, clock, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return await InjuryAccess.ListAsync(squad, injuries, documents, clock, cancellationToken);
    }
}
