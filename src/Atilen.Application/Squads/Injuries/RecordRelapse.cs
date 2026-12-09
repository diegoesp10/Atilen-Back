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

// La lesión superada vuelve: se registra como una nueva del mismo tipo, enlazada a aquella, que conserva su alta y sus días.
public sealed record RecordRelapseCommand(
    Guid SquadId,
    Guid InjuryId,
    [property: Description("Fecha del parte de la recaída: no antes del alta de la lesión anterior ni después de hoy.")]
    DateOnly StartedOn,
    [property: Description("Fecha prevista de vuelta; si no se indica se propone con la duración media del tipo.")]
    DateOnly? ExpectedReturnOn,
    [property: Description("Motivo o detalle, opcional (hasta 300 caracteres).")]
    string? Reason,
    [property: Description("Partido de liga en que se lesionó (GET /api/squads/{squadId}/injury-occasions).")]
    Guid? MatchId = null,
    [property: Description("Entrenamiento de la plantilla en que se lesionó. Sin partido ni entrenamiento, fue en otro sitio o no se sabe.")]
    Guid? TrainingSessionId = null,
    [property: Description("Sitio del cuerpo; si no se indica, el de la lesión anterior (es la misma lesión que vuelve).")]
    string? Site = null,
    [property: Description("Lado; si no se indica, el de la lesión anterior.")]
    BodySide? Side = null,
    [property: Description("Grado de la recaída, si el tipo lo lleva y se sabe: I, II o III.")]
    InjuryGrade? Grade = null,
    [property: Description("Cómo se produjo la recaída, si se sabe: Contact, NonContact u Overuse.")]
    InjuryMechanism? Mechanism = null) : ICommand<IReadOnlyList<InjuryDto>>;

internal sealed class RecordRelapseValidator : AbstractValidator<RecordRelapseCommand>
{
    public RecordRelapseValidator()
    {
        RuleFor(x => x.SquadId).NotEmpty();
        RuleFor(x => x.InjuryId).NotEmpty();
        RuleFor(x => x.Site).MaximumLength(BodySite.CodeMaxLength).WithName("Sitio del cuerpo");
        RuleFor(x => x.Reason).MaximumLength(300);
        RuleFor(x => x.ExpectedReturnOn).GreaterThanOrEqualTo(x => x.StartedOn).When(x => x.ExpectedReturnOn.HasValue)
            .WithCatalogMessage(ErrorCode.InjuryDatesInvalid);
    }
}

internal sealed class RecordRelapseHandler(
    ICurrentUser currentUser, ISquadStore squads, ICoachStore coaches, IClubStore clubs, IInjuryStore injuries, IInjuryDocumentStore documents,
    IInjuryProposalStore proposals, IAlertStore alerts, IMatchStore matches, ITeamStore teams, ITrainingStore trainings, IUnitOfWork unitOfWork,
    TimeProvider clock, IBodySiteStore sites)
    : ICommandHandler<RecordRelapseCommand, IReadOnlyList<InjuryDto>>
{
    public async Task<IReadOnlyList<InjuryDto>> Handle(RecordRelapseCommand command, CancellationToken cancellationToken)
    {
        var squad = await Resolvers.SquadForStaffAsync(squads, currentUser, clubs, command.SquadId, clock, cancellationToken);
        var previous = await InjuryAccess.InjuryOfAsync(squad, command.InjuryId, injuries, cancellationToken);
        InjuryAccess.EnsurePlayerInSquad(squad, previous);
        previous.EnsureNotContinued();
        InjuryAccess.EnsureNotFuture(command.StartedOn, ErrorCode.InjuryStartInFuture, clock);

        var player = squad.ActivePlayers.FirstOrDefault(p => p.Id == previous.SquadPlayerId)
            ?? throw new NotFoundException(ErrorCode.SquadPlayerNotFound, previous.SquadPlayerId);
        var current = await injuries.GetBySquadAsync(squad.Id, cancellationToken);
        if (current.Any(i => i.IsActive && i.SquadPlayerId == player.Id))
            throw new ConflictException(ErrorCode.InjuryAlreadyActive, player.FullName);

        var type = previous.TypeDefinition;
        var expected = command.ExpectedReturnOn ?? (type.AverageDays is { } days ? command.StartedOn.AddDays(days) : null);
        // Es la misma lesión que vuelve: si no se dice otra cosa, en el mismo sitio y del mismo lado.
        var detail = await BodySiteCatalog.DetailAsync(
            sites, command.Site ?? previous.SiteCode, command.Side ?? previous.Side, command.Grade, command.Mechanism, cancellationToken);
        var editor = await Resolvers.CurrentEditorAsync(currentUser, coaches, clubs, cancellationToken);
        var now = clock.GetUtcNow();
        var occasion = await InjuryOccasions.ResolveAsync(squad, command.MatchId, command.TrainingSessionId, null, matches, teams, trainings, now, cancellationToken);
        var relapse = PlayerInjury.Create(
            squad, player, editor, type, command.Reason, command.StartedOn, expected, now, relapseOf: previous, occasion: occasion, detail: detail);
        injuries.Add(relapse);
        await InjuryOccasions.SyncProposalsAsync(squad, relapse, editor, proposals, clubs, alerts, clock, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return await InjuryAccess.ListAsync(squad, injuries, documents, clock, cancellationToken);
    }
}
