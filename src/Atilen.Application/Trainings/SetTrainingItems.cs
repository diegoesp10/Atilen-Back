using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Squads;
using Atilen.Domain.Trainings;
using FluentValidation;

namespace Atilen.Application.Trainings;

public sealed record SetTrainingItemsCommand(Guid SquadId, Guid SessionId, IReadOnlyList<TrainingItemInput> Items) : ICommand<TrainingSessionDto>;

internal sealed class SetTrainingItemsValidator : AbstractValidator<SetTrainingItemsCommand>
{
    public SetTrainingItemsValidator()
    {
        RuleFor(x => x.SquadId).NotEmpty();
        RuleFor(x => x.SessionId).NotEmpty();
        RuleFor(x => x.Items).NotNull();
        RuleFor(x => x.Items.Count).LessThanOrEqualTo(TrainingCatalog.MaxItems).WithCatalogMessage(ErrorCode.TrainingItemsTooMany, TrainingCatalog.MaxItems);
        RuleForEach(x => x.Items).SetValidator(new TrainingItemInputValidator());
    }
}

internal sealed class SetTrainingItemsHandler(ICurrentUser currentUser, ISquadStore squads, IClubStore clubs, ITrainingStore trainings, IExerciseStore exercises, ITrialPlayerStore trials, IUnitOfWork unitOfWork, IInjuryStore injuries, TimeProvider clock)
    : ICommandHandler<SetTrainingItemsCommand, TrainingSessionDto>
{
    public async Task<TrainingSessionDto> Handle(SetTrainingItemsCommand command, CancellationToken cancellationToken)
    {
        var squad = await Resolvers.SquadForStaffAsync(squads, currentUser, clubs, command.SquadId, clock, cancellationToken);
        var session = await TrainingAccess.SessionOfAsync(squad, command.SessionId, trainings, cancellationToken);
        session.ReplaceItems(await TrainingAccess.DraftsAsync(command.Items, squad.Id, exercises, cancellationToken), clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await TrainingAccess.DetailAsync(session, squad, currentUser, clock, clubs, trials, injuries, cancellationToken);
    }
}
