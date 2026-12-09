using System.ComponentModel;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Federations;
using Atilen.Domain.Players;
using FluentValidation;

namespace Atilen.Application.Squads.FederationRoster;

// Si se pueden traer las fichas de la federación a una plantilla y, si no, por qué.
public enum FederationRosterAvailability
{
    Available = 1,
    // La app aún no sabe leer las fichas de la federación de esa comunidad.
    NoSource = 2,
    // La plantilla es de una temporada pasada: la federación solo publica las de la temporada en curso.
    PastSeason = 3,
    // La federación no publica las fichas de los equipos de esa categoría (Asturias, las de 1ª y 2ª RFEF).
    NotPublished = 4,
    // El equipo aún no está enlazado con la web de la federación.
    TeamNotLinked = 5,
}

[Description("De qué federación se traen las fichas de una plantilla: la de la comunidad de su equipo.")]
public sealed record FederationRosterSourceDto(
    [property: Description("La comunidad del equipo: la que eligió su club o, si no, la de la provincia de su ficha o la de su liga.")]
    Community Community,
    [property: Description("Su nombre para enseñarlo («Asturias»).")]
    string CommunityName,
    [property: Description("Available: se pueden traer. NoSource: la app aún no lee esa federación. PastSeason: la plantilla es de otra temporada. NotPublished: la federación no publica las fichas de esa categoría. TeamNotLinked: el equipo aún no está enlazado con su web.")]
    FederationRosterAvailability Availability,
    [property: Description("La categoría de la liga del equipo, para explicar NotPublished.")]
    string? Category);

[Description("Las fichas que publica la federación para el equipo, comparadas con la plantilla: solo se añaden las que elija el cuerpo técnico, cada una con su posición.")]
public sealed record FederationRosterPreviewDto(
    Community Community,
    string CommunityName,
    [property: Description("Cuántas personas tiene con ficha el equipo en la federación.")]
    int Published,
    [property: Description("Cuántas de ellas ya están en la plantilla.")]
    int AlreadyIn,
    [property: Description("Las que no están: candidatas a ficha nueva, por nombre.")]
    IReadOnlyList<FederationNewPlayerDto> New,
    [property: Description("Las que están en el grupo «De baja» de la plantilla: no se duplican; se reincorporan desde ahí si vuelven.")]
    IReadOnlyList<FederationLeftPlayerDto> Left,
    [property: Description("Las que encajan con una ficha de la plantilla que también encaja con otra persona de la federación («Pablo García» con «Pablo García Mazo» y «Pablo García Martínez»): no se sabe si ya están, así que no se pueden añadir hasta que esa ficha lleve el nombre completo.")]
    IReadOnlyList<FederationUnclearPlayerDto> Unclear);

public sealed record FederationNewPlayerDto(
    [property: Description("El nombre que tendrá la ficha («Miguel Alonso Criado»), tal como lo hay que mandar al importar.")]
    string FullName,
    [property: Description("La posición que publica para esa persona la plantilla publicada del equipo, para proponerla; la federación no la publica.")]
    Position? SuggestedPosition,
    [property: Description("Una ficha de la plantilla con su mismo primer apellido que no casa con nadie de la federación: puede ser la misma persona con otro nombre (un apodo), así que no se propone añadirla.")]
    string? PossibleMatch,
    [property: Description("La federación solo publica su nombre de pila: no se sabe si ya está en la plantilla, así que no se propone añadirla.")]
    bool GivenNameOnly);

public sealed record FederationLeftPlayerDto(Guid SquadPlayerId, string FullName);

public sealed record FederationUnclearPlayerDto(
    [property: Description("El nombre de la persona en la federación.")]
    string FullName,
    Guid SquadPlayerId,
    [property: Description("La ficha de la plantilla con la que encaja (y con alguien más).")]
    string SquadPlayerName);

public sealed record GetFederationRosterSourceQuery(Guid SquadId) : IQuery<FederationRosterSourceDto>;

public sealed record PreviewFederationRosterQuery(Guid SquadId) : IQuery<FederationRosterPreviewDto>;

public sealed record FederationRosterChoice(
    [property: Description("El nombre de una de las fichas nuevas de la vista previa (FederationNewPlayerDto.FullName).")]
    string FullName,
    [property: Description("Obligatoria: Goalkeeper, Defender, Midfielder o Forward.")]
    Position? Position);

public sealed record ImportFederationRosterCommand(Guid SquadId, IReadOnlyList<FederationRosterChoice> Players) : ICommand<SquadDetailDto>;

internal sealed class ImportFederationRosterValidator : AbstractValidator<ImportFederationRosterCommand>
{
    public const int MaxPlayers = 60;

    public ImportFederationRosterValidator()
    {
        RuleFor(x => x.SquadId).NotEmpty();
        RuleFor(x => x.Players).NotEmpty().Must(p => p.Count <= MaxPlayers).WithName("players");
        RuleForEach(x => x.Players).ChildRules(player =>
        {
            player.RuleFor(p => p.FullName).NotEmpty().MaximumLength(150).WithName("fullName");
            player.RuleFor(p => p.Position).NotNull().WithCatalogMessage(ErrorCode.PlayerPositionRequired).IsInEnum();
        });
    }
}
