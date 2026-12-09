using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Push;
using Atilen.Application.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Push;
using Microsoft.Extensions.Logging;

namespace Atilen.Application.Push;

internal static class PushAccess
{
    // Entre una prueba y la siguiente al mismo dispositivo.
    public static readonly TimeSpan TestCooldown = TimeSpan.FromSeconds(10);
    // Esperas antes de repetir un envío que falló por algo pasajero.
    private static readonly TimeSpan[] RetryDelays = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5)];

    // Manda la notificación y repite lo pasajero. Que su servicio no conozca un dispositivo recién activado también lo es:
    // pasa con la primera suscripción de un navegador durante unos segundos.
    public static async Task<PushDelivery> SendAsync(
        IPushSender sender, PushDevice device, PushMessage message, TimeProvider clock, ILogger logger, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            var outcome = await sender.SendAsync(device, message, cancellationToken);
            if (outcome == PushDelivery.Gone && device.IsNew(clock.GetUtcNow())) outcome = PushDelivery.Retry;
            if (outcome != PushDelivery.Retry || attempt >= RetryDelays.Length) return outcome;
            logger.LogInformation("Reintento de la notificación push al dispositivo {DeviceId} (intento {Attempt})", device.Id, attempt + 2);
            await Task.Delay(RetryDelays[attempt], clock, cancellationToken);
        }
    }

    // Las notificaciones son de las cuentas con perfil (club, técnico o jugador); el administrador no tiene avisos.
    public static Guid AccountOf(ICurrentUser user)
    {
        if (!user.IsAuthenticated || user.UserId is not { } userId) throw new UnauthenticatedException();
        if (user.IsAdmin || user.AccountType is null) throw new ForbiddenException(ErrorCode.AuthAdminReadOnly);
        return userId;
    }

    public static async Task<PushSettingsDto> SettingsAsync(
        Guid userId, AccountType? type, IPushDeviceStore devices, IPushSettingsStore settings, IPushSender sender, PushOptions options,
        CancellationToken cancellationToken)
    {
        var mine = await settings.GetByUserAsync(userId, cancellationToken);
        var kinds = PushKinds.For(type).Select(k => new PushKindDto(k.Kind, k.Label, k.Description, mine?.Wants(k.Kind) ?? true)).ToList();
        var list = await devices.GetByUserAsync(userId, cancellationToken);
        return new PushSettingsDto(
            sender.IsConfigured,
            sender.IsConfigured ? options.PublicKey : null,
            kinds,
            list.OrderByDescending(d => d.CreatedAt).Select(d => new PushDeviceDto(d.Id, d.Label, d.CreatedAt, d.LastPushAt)).ToList());
    }

    // Aplica al dispositivo lo que ha contestado su servicio push; true si se ha quitado.
    public static bool Apply(PushDevice device, PushDelivery outcome, IPushDeviceStore devices, DateTimeOffset now)
    {
        switch (outcome)
        {
            case PushDelivery.Delivered:
                device.Delivered(now);
                return false;
            case PushDelivery.Gone:
                devices.Remove(device);
                return true;
            case PushDelivery.Rejected when device.Rejected():
                devices.Remove(device);
                return true;
            default:
                return false;
        }
    }
}
