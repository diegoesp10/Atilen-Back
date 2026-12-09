using System.Buffers.Text;
using System.Security.Cryptography;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Push;
using Atilen.Domain.Alerts;
using Atilen.Domain.Push;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Atilen.Application.Tests.PushNotifications;

// Notificaciones push de los avisos: suscripciones de cada navegador, lo que se enseña en la pantalla de bloqueo, los
// servicios admitidos y el reparto de cada aviso nuevo a los dispositivos de su destinatario.
internal sealed class PushWorld
{
    public static readonly DateTimeOffset Now = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);

    public const string Endpoint = "https://fcm.googleapis.com/fcm/send/abcDEF123:APA91b";

    public static string PublicKey()
    {
        using var ecdh = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var q = ecdh.ExportParameters(false).Q;
        return Base64Url.EncodeToString([0x04, .. q.X!, .. q.Y!]);
    }

    public static string Secret() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16));

    // Por defecto, activado hace días: los recién activados tienen su propia regla (IsNew).
    public static PushDevice Device(Guid userId, string endpoint = Endpoint, string? auth = null, DateTimeOffset? since = null) =>
        PushDevice.Subscribe(userId, endpoint, PublicKey(), auth ?? Secret(), "Chrome en Windows", since ?? Now.AddDays(-3));

    public FakeDevices Devices { get; } = new();
    public FakeSettings Settings { get; } = new();
    public FakeQueue Queue { get; } = new();
    public FakeSender Sender { get; } = new();
    public CountingUnitOfWork UnitOfWork { get; } = new();
    // El reloj de la prueba: la espera entre reintentos no espera de verdad.
    public InstantTimers Clock { get; } = new(Now);

    public Guid Account(Guid profileId)
    {
        var user = Guid.NewGuid();
        Devices.Owners[profileId] = user;
        return user;
    }

    public PushDevice AddDevice(Guid userId, string endpoint, string? auth = null, DateTimeOffset? since = null)
    {
        var device = Device(userId, endpoint, auth, since);
        Devices.Add(device);
        return device;
    }

    public Task<PushTestDto> Test(ICurrentUser user, string endpoint) =>
        new SendTestPushHandler(user, Devices, Sender, UnitOfWork, Clock, NullLogger<SendTestPushHandler>.Instance)
            .Handle(new SendTestPushCommand(endpoint), default);

    public Alert Raise(Alert alert)
    {
        Queue.Alerts.Add(alert);
        return alert;
    }

    public Task<PushDispatchResult> Dispatch() =>
        new DispatchPushesHandler(Queue, Devices, Settings, Sender, UnitOfWork, Options.Create(new PushOptions()), Clock, NullLogger<DispatchPushesHandler>.Instance)
            .Handle(new DispatchPushesCommand(), default);

    public Task<PushSettingsDto> Subscribe(ICurrentUser user, string endpoint, string auth) =>
        new SubscribePushHandler(user, Devices, Settings, Sender, Options.Create(new PushOptions()), UnitOfWork, Clock)
            .Handle(new SubscribePushCommand(endpoint, PublicKey(), auth, "Chrome en Windows"), default);
}
