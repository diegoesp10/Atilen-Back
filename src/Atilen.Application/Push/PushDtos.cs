using System.ComponentModel;
using Atilen.Domain.Alerts;

namespace Atilen.Application.Push;

public sealed record PushConfigDto(
    [property: Description("El servidor tiene claves VAPID: se pueden activar las notificaciones push.")]
    bool Available,
    [property: Description("Clave pública VAPID (base64url) para PushManager.subscribe (applicationServerKey).")]
    string? PublicKey);

public sealed record PushKindDto(
    AlertKind Kind,
    string Label,
    string Description,
    [property: Description("false si la cuenta lo ha silenciado: sigue llegando a la campanita, pero no como notificación.")]
    bool Enabled);

public sealed record PushDeviceDto(
    Guid Id,
    [property: Description("Navegador y sistema, para reconocerlo: «Chrome en Windows», «Safari en iPhone»...")]
    string Label,
    DateTimeOffset CreatedAt,
    [property: Description("Última notificación que aceptó su servicio push.")]
    DateTimeOffset? LastPushAt);

public sealed record PushSettingsDto(
    bool Available,
    string? PublicKey,
    [property: Description("Los tipos de aviso que pueden llegar a esta cuenta, cada uno con su interruptor.")]
    IReadOnlyList<PushKindDto> Kinds,
    [property: Description("Los navegadores (móvil u ordenador) que reciben las notificaciones de la cuenta.")]
    IReadOnlyList<PushDeviceDto> Devices);

public enum PushDeviceState
{
    // Recibe las notificaciones de esta cuenta.
    Mine = 1,

    // Recibía las de otra cuenta: se ha desvinculado y hay que activarlas otra vez para esta.
    Released = 2,

    // El servidor no la tiene (se quitó desde otro dispositivo o caducó).
    Unknown = 3,
}

public sealed record PushDeviceCheckDto(PushDeviceState State, Guid? DeviceId);

public sealed record PushTestDto(
    [property: Description("El servicio push del navegador la ha aceptado: debería salir en unos segundos.")]
    bool Delivered,
    [property: Description("La suscripción ya no existía y se ha quitado: hay que volver a activarlas.")]
    bool Removed);
