using System.ComponentModel;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Squads.Suspensions;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Matches;
using Atilen.Domain.Performances;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using FluentValidation;

namespace Atilen.Application.Squads.Suggestions;

public sealed record ResolveSuggestionCommand(
    Guid SquadId,
    Guid SuggestionId,
    [property: Description("true aprueba y escribe la línea en el acta; false la rechaza.")]
    bool Approve,
    [property: Description("Nota para el jugador, opcional (hasta 500 caracteres).")]
    string? Note) : ICommand<IReadOnlyList<SuggestionDto>>;

internal sealed class ResolveSuggestionValidator : AbstractValidator<ResolveSuggestionCommand>
{
    public ResolveSuggestionValidator()
    {
        RuleFor(x => x.SquadId).NotEmpty();
        RuleFor(x => x.SuggestionId).NotEmpty();
        RuleFor(x => x.Note).MaximumLength(PerformanceSuggestion.MaxMessageLength);
    }
}

internal sealed class ResolveSuggestionHandler(
    ICurrentUser currentUser,
    ISquadStore squads,
    IMatchStore matches,
    ITeamStore teams,
    ICoachStore coaches,
    IClubStore clubs,
    IPerformanceStore performances,
    IPerformanceSuggestionStore suggestions,
    IUnitOfWork unitOfWork,
    SuspensionReader suspensions,
    TimeProvider clock) : ICommandHandler<ResolveSuggestionCommand, IReadOnlyList<SuggestionDto>>
{
    public async Task<IReadOnlyList<SuggestionDto>> Handle(ResolveSuggestionCommand command, CancellationToken cancellationToken)
    {
        var squad = await Resolvers.SquadForStaffAsync(squads, currentUser, clubs, command.SquadId, clock, cancellationToken);
        var suggestion = await suggestions.GetByIdAsync(command.SuggestionId, cancellationToken);
        if (suggestion is null || suggestion.SquadId != squad.Id)
            throw new NotFoundException(ErrorCode.SuggestionNotFound, command.SuggestionId);

        var now = clock.GetUtcNow();

        if (command.Approve)
        {
            // La línea se escribe en el acta en nombre de quien aprueba: el técnico o el club, que hace lo mismo que él.
            var recorder = await Resolvers.CurrentEditorAsync(currentUser, coaches, clubs, cancellationToken);

            var match = await matches.GetByIdAsync(suggestion.MatchId, cancellationToken)
                ?? throw new NotFoundException(ErrorCode.MatchNotFound, suggestion.MatchId);
            var entry = squad.GetPlayer(suggestion.SquadPlayerId);
            var current = (await performances.GetBySquadAndMatchAsync(squad.Id, match.Id, cancellationToken))
                .FirstOrDefault(p => p.SquadPlayerId == entry.Id);

            if (current is null)
            {
                // Como en el acta: a un sancionado no se le abre línea en el partido de su sanción.
                if ((await suspensions.LoadAsync(squad, cancellationToken)).On(entry.Id, match.Id) is { } suspension)
                    throw new DomainException(ErrorCode.SheetPlayerSuspended, entry.FullName, SuspensionReader.ReasonInSentence(suspension));
                performances.Add(PlayerMatchPerformance.Record(squad, entry, match, recorder, suggestion.ToStats(), now));
            }
            else
                // La sugerencia del jugador no trae el detalle que apunta el cuerpo técnico: se conserva el de la línea.
                current.Update(suggestion.ToStats(current.Notes) with
                {
                    Fouls = current.Fouls,
                    BallLosses = current.BallLosses,
                    Recoveries = current.Recoveries,
                    PassesCompleted = current.PassesCompleted,
                    PassesAttempted = current.PassesAttempted,
                    Clearances = current.Clearances,
                }, entry, match, recorder, now);

            suggestion.Approve(currentUser.CoachId, currentUser.ClubId, command.Note, now);
        }
        else
        {
            suggestion.Decline(currentUser.CoachId, currentUser.ClubId, command.Note, now);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        var list = await suggestions.GetBySquadAsync(squad.Id, cancellationToken);
        return await SuggestionMapper.ToDtosAsync(list, squad, matches, teams, performances, coaches, clubs, cancellationToken);
    }
}
