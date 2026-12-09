using System.ComponentModel;
using Atilen.Application.Matches;
using Atilen.Application.Performances;
using Atilen.Domain.Performances;

namespace Atilen.Application.Squads.Suggestions;

public sealed record SuggestedStatsDto(
    bool Started,
    int MinutesPlayed,
    int Goals,
    int Assists,
    int Shots,
    int ShotsOnTarget,
    int KeyPasses,
    int Tackles,
    int Interceptions,
    int Saves,
    int YellowCards,
    bool RedCard);

public sealed record SuggestionDto(
    Guid Id,
    Guid SquadId,
    SquadPlayerDto Player,
    MatchDto Match,
    [property: Description("Línea que propone el jugador.")]
    SuggestedStatsDto Proposed,
    [property: Description("Línea actual del acta, si existe; null si el jugador propone una entrada nueva.")]
    PerformanceDto? Current,
    string? Message,
    SuggestionStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ResolvedAt,
    [property: Description("Quién la decidió: nombre del técnico o del club.")]
    string? ResolvedBy,
    string? ResolutionNote);
