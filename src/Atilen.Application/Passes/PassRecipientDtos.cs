using System.ComponentModel;

namespace Atilen.Application.Passes;

public enum PassRecipientKind
{
    Club = 1,
    Coach = 2,
    Player = 3,
}

// La cuenta a la que se manda un pase, por su perfil (el club, el técnico o el jugador), nunca por su cuenta de acceso.
public sealed record PassRecipientRef(PassRecipientKind Kind, Guid Id);

public sealed record PassRecipientDto(
    PassRecipientKind Kind,
    [property: Description("Id del club, del técnico o del jugador: es lo que va en sendTo al generar el pase.")]
    Guid Id,
    string Name,
    [property: Description("Por qué sale: «Club», «Técnico» con sus equipos de hoy, «Jugador» con su equipo (de tus plantillas) o, de quien ya trató contigo, si pidió acceso, canjeó o recibió un pase.")]
    string Detail);
