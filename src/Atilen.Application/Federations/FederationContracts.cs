using System.ComponentModel;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Federations;
using FluentValidation;

namespace Atilen.Application.Federations;

[Description("Una federación de fútbol: la nacional (RFEF) o la de una comunidad autónoma, con el correo al que la app manda los cambios de horario acordados de sus ligas.")]
public sealed record FederationDto(
    [property: Description("La comunidad autónoma; null en la Federación Nacional.")]
    Community? Community,
    [property: Description("«Federación Nacional (RFEF)» o el nombre de la comunidad («Asturias»).")]
    string Name,
    [property: Description("El correo de la federación; null si el administrador aún no lo ha puesto (los clubes imprimen el acuerdo).")]
    string? Email,
    [property: Description("A la atención de quién va el correo («Comité de Competición…»), si se ha puesto.")]
    string? Attention,
    DateTimeOffset? UpdatedAt)
{
    public static FederationDto Of(Community? community, FederationContact? contact) =>
        new(community, FederationContact.FederationName(community), contact?.Email, contact?.Name, contact?.UpdatedAt);
}

[Description("Una comunidad autónoma (o ciudad autónoma) de la lista fija, con su nombre.")]
public sealed record CommunityDto(Community Community, string Name);

[Description("Las federaciones para la administración: la nacional y la de cada comunidad autónoma, por orden alfabético.")]
public sealed record FederationsDto(FederationDto National, IReadOnlyList<FederationDto> Communities);

// De dónde sale la comunidad de un equipo, en este orden.
public enum CommunitySource
{
    // La ha elegido su club en Configuración.
    Club = 1,
    // La provincia de la ficha del equipo en la federación.
    Province = 2,
    // Donde se juega su liga (la 3.ª RFEF · Grupo 2 es asturiana) o la comunidad que la organiza.
    League = 3,
    // Ninguna de las anteriores: Asturias.
    Default = 4,
}

[Description("Las dos federaciones de un equipo: la nacional y la de su comunidad autónoma.")]
public sealed record TeamFederationsDto(
    Guid TeamId,
    string TeamName,
    Community Community,
    [property: Description("De dónde sale la comunidad: Club (la eligió su club), Province (la provincia de su ficha), League (su liga) o Default (Asturias).")]
    CommunitySource CommunitySource,
    FederationDto National,
    [property: Description("La federación de su comunidad autónoma.")]
    FederationDto Regional);

[Description("Las federaciones del club que mira: la comunidad que vale ahora, si la ha elegido él, la que saldría sola y las dos federaciones.")]
public sealed record ClubFederationsDto(
    Community Community,
    [property: Description("La comunidad que ha elegido el club; null si se saca sola.")]
    Community? Chosen,
    [property: Description("La comunidad que sale sola (sin elegir ninguna), por la provincia o la liga de sus equipos; si no, Asturias.")]
    Community Detected,
    CommunitySource DetectedFrom,
    FederationDto National,
    FederationDto Regional,
    [property: Description("Las comunidades que se pueden elegir.")]
    IReadOnlyList<CommunityDto> Communities);

public sealed record ListFederationsQuery : IQuery<FederationsDto>;

// Community null: la Federación Nacional.
public sealed record SetFederationCommand(Community? Community, string? Email, string? Attention) : ICommand<FederationsDto>;

public sealed record GetTeamFederationsQuery(Guid TeamId) : IQuery<TeamFederationsDto>;

public sealed record GetMyClubFederationsQuery : IQuery<ClubFederationsDto>;

public sealed record SetMyClubCommunityCommand(Community? Community) : ICommand<ClubFederationsDto>;

internal sealed class SetFederationValidator : AbstractValidator<SetFederationCommand>
{
    public SetFederationValidator()
    {
        RuleFor(x => x.Community).Must(c => c is null || Communities.IsDefined(c.Value)).WithCatalogMessage(ErrorCode.FederationCommunityNotFound);
        RuleFor(x => x.Email).EmailAddress().MaximumLength(FederationContact.MaxEmailLength).When(x => !string.IsNullOrWhiteSpace(x.Email)).WithName("email");
        RuleFor(x => x.Attention).MaximumLength(FederationContact.MaxNameLength).WithName("attention");
    }
}

internal sealed class SetMyClubCommunityValidator : AbstractValidator<SetMyClubCommunityCommand>
{
    public SetMyClubCommunityValidator() =>
        RuleFor(x => x.Community).Must(c => c is null || Communities.IsDefined(c.Value)).WithCatalogMessage(ErrorCode.FederationCommunityNotFound);
}
