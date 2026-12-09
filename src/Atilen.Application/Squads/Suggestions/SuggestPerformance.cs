using System.ComponentModel;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Matches;
using Atilen.Domain.Performances;
using Atilen.Domain.Players;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using FluentValidation;

namespace Atilen.Application.Squads.Suggestions;

public sealed record SuggestPerformanceCommand(
    Guid MatchId,
    bool Started,
    [property: Description("0-120.")]
    int MinutesPlayed,
    int Goals,
    int Assists,
    int Shots,
    int ShotsOnTarget,
    int KeyPasses,
    int Tackles,
    int Interceptions,
    int Saves,
    [property: Description("0-2; con 2 amarillas hay que marcar la roja.")]
    int YellowCards,
    bool RedCard,
    [property: Description("Explicación para el cuerpo técnico, opcional (hasta 500 caracteres).")]
    string? Message) : ICommand<SuggestionDto>
{
    public PerformanceStats ToStats() => new(
        Started, MinutesPlayed, Goals, Assists, Shots, ShotsOnTarget, KeyPasses,
        Tackles, Interceptions, Saves, YellowCards, RedCard, null);
}

internal sealed class SuggestPerformanceValidator : AbstractValidator<SuggestPerformanceCommand>
{
    public SuggestPerformanceValidator()
    {
        RuleFor(x => x.MatchId).NotEmpty();
        RuleFor(x => x.MinutesPlayed).InclusiveBetween(0, PerformanceStats.MaxMinutes);
        RuleFor(x => x.Goals).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Assists).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Shots).GreaterThanOrEqualTo(0);
        RuleFor(x => x.ShotsOnTarget).GreaterThanOrEqualTo(0).LessThanOrEqualTo(x => x.Shots)
            .WithCatalogMessage(ErrorCode.SheetShotsOnTarget);
        RuleFor(x => x.KeyPasses).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Tackles).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Interceptions).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Saves).GreaterThanOrEqualTo(0);
        RuleFor(x => x.YellowCards).InclusiveBetween(0, 2);
        RuleFor(x => x.Message).MaximumLength(PerformanceSuggestion.MaxMessageLength);
    }
}

internal sealed class SuggestPerformanceHandler(
    ICurrentUser currentUser,
    IPlayerStore players,
    ISquadStore squads,
    IMatchStore matches,
    ITeamStore teams,
    ICoachStore coaches,
    IClubStore clubs,
    IPerformanceStore performances,
    IPerformanceSuggestionStore suggestions,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<SuggestPerformanceCommand, SuggestionDto>
{
    public async Task<SuggestionDto> Handle(SuggestPerformanceCommand command, CancellationToken cancellationToken)
    {
        var player = await Resolvers.CurrentPlayerAsync(currentUser, players, cancellationToken);
        var squad = await squads.GetByPlayerAsync(player.Id, cancellationToken)
            ?? throw new ForbiddenException(ErrorCode.PlayerNotInSquad);
        var entry = squad.PlayerEntryOf(player.Id)
            ?? throw new ForbiddenException(ErrorCode.PlayerNotInSquad);

        var match = await matches.GetByIdAsync(command.MatchId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.MatchNotFound, command.MatchId);

        var existing = await suggestions.GetByPlayerAsync(player.Id, cancellationToken);
        if (existing.Any(s => s.IsPending && s.MatchId == match.Id && s.SquadPlayerId == entry.Id))
            throw new ConflictException(ErrorCode.SuggestionPendingExists);

        var suggestion = PerformanceSuggestion.Create(squad, entry, player.Id, match, command.ToStats(), command.Message, clock.GetUtcNow());
        suggestions.Add(suggestion);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var dtos = await SuggestionMapper.ToDtosAsync([suggestion], squad, matches, teams, performances, coaches, clubs, cancellationToken);
        return dtos[0];
    }
}
