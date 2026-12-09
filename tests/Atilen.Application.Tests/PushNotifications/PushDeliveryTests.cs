using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Push;
using Atilen.Application.Push;
using Atilen.Domain.Alerts;
using Atilen.Domain.Push;
using static Atilen.Application.Tests.PushNotifications.PushWorld;

namespace Atilen.Application.Tests.PushNotifications;

// El reparto de cada aviso nuevo a los dispositivos de su destinatario, los reintentos y la notificación de prueba.
public class PushDeliveryTests
{
    [Fact]
    public async Task Each_new_alert_goes_once_to_the_devices_of_its_recipient()
    {
        var world = new PushWorld();
        var player = Guid.NewGuid();
        var user = world.Account(player);
        var phone = world.AddDevice(user, "https://fcm.googleapis.com/fcm/send/phone");
        var laptop = world.AddDevice(user, "https://updates.push.services.mozilla.com/wpush/v2/laptop");
        var alert = world.Raise(Alert.ForPlayer(player, AlertKind.MatchCallUp, "callup:m:p:1", "Convocado", "Firma la convocatoria.", "/mi-agenda/convocatorias", null, Now));

        var result = await world.Dispatch();
        var again = await world.Dispatch();

        Assert.Equal(1, result.Alerts);
        Assert.Equal(2, result.Delivered);
        Assert.Equal(0, again.Alerts);
        Assert.Equal(2, world.Sender.Sent.Count);
        Assert.All(world.Sender.Sent, s => Assert.Equal(alert.Id, s.Message.AlertId));
        Assert.Equal(Now, phone.LastPushAt);
        Assert.Equal(Now, laptop.LastPushAt);
    }

    [Fact]
    public async Task Muted_seen_and_old_alerts_do_not_go_out()
    {
        var world = new PushWorld();
        var player = Guid.NewGuid();
        var user = world.Account(player);
        world.AddDevice(user, Endpoint);
        var settings = PushSettings.For(user);
        settings.Set(AlertKind.MatchNotCalledUp, false);
        world.Settings.Add(settings);

        world.Raise(Alert.ForPlayer(player, AlertKind.MatchNotCalledUp, "no:1", "No convocado", "Esta vez no.", null, null, Now));
        var seen = world.Raise(Alert.ForPlayer(player, AlertKind.TrainingCall, "training:1", "Entrenamiento", "Martes.", null, null, Now));
        seen.MarkSeen(Now);
        world.Raise(Alert.ForPlayer(player, AlertKind.TrainingCall, "training:2", "Entrenamiento", "Jueves.", null, null, Now.AddHours(-13)));

        var result = await world.Dispatch();

        Assert.Empty(world.Sender.Sent);
        Assert.Equal(1, result.Alerts);
        Assert.Equal(2, result.Skipped);
        Assert.All(world.Queue.Alerts, a => Assert.NotNull(a.PushedAt));
    }

    [Fact]
    public async Task A_subscription_that_no_longer_exists_is_removed_and_a_passing_failure_is_retried()
    {
        var world = new PushWorld();
        var player = Guid.NewGuid();
        var user = world.Account(player);
        var gone = world.AddDevice(user, "https://fcm.googleapis.com/fcm/send/gone");
        var flaky = world.AddDevice(user, "https://fcm.googleapis.com/fcm/send/flaky");
        world.Sender.Answers[gone.Endpoint] = new Queue<PushDelivery>([PushDelivery.Gone]);
        world.Sender.Answers[flaky.Endpoint] = new Queue<PushDelivery>([PushDelivery.Retry, PushDelivery.Delivered]);
        world.Raise(Alert.ForPlayer(player, AlertKind.TrainingCall, "training:1", "Entrenamiento", "Martes.", null, null, Now));

        var result = await world.Dispatch();

        Assert.Equal(1, result.Removed);
        Assert.Equal(1, result.Delivered);
        Assert.DoesNotContain(gone, world.Devices.All);
        Assert.Contains(flaky, world.Devices.All);
        Assert.Equal(3, world.Sender.Sent.Count);
    }

    [Fact]
    public async Task A_device_just_activated_is_kept_while_its_service_does_not_know_it_yet()
    {
        var world = new PushWorld();
        var player = Guid.NewGuid();
        var user = world.Account(player);
        var late = world.AddDevice(user, "https://fcm.googleapis.com/fcm/send/late", since: Now.AddSeconds(-2));
        var unknown = world.AddDevice(user, "https://fcm.googleapis.com/fcm/send/unknown", since: Now.AddSeconds(-30));
        world.Sender.Answers[late.Endpoint] = new Queue<PushDelivery>([PushDelivery.Gone, PushDelivery.Delivered]);
        world.Sender.Answers[unknown.Endpoint] = new Queue<PushDelivery>([PushDelivery.Gone, PushDelivery.Gone, PushDelivery.Gone]);
        world.Raise(Alert.ForPlayer(player, AlertKind.TrainingCall, "training:1", "Entrenamiento", "Martes.", null, null, Now));

        var result = await world.Dispatch();

        Assert.Equal(1, result.Delivered);
        Assert.Equal(0, result.Removed);
        Assert.Contains(late, world.Devices.All);
        Assert.Contains(unknown, world.Devices.All);
        Assert.Equal(5, world.Sender.Sent.Count);
        Assert.True(late.IsNew(Now));
        Assert.False(late.IsNew(Now.AddMinutes(3)));
    }

    [Fact]
    public async Task The_test_notification_retries_a_device_just_activated_and_removes_one_that_no_longer_exists()
    {
        var world = new PushWorld();
        var user = new User(Guid.NewGuid(), AccountType.Player);
        var fresh = world.AddDevice(user.Id, "https://fcm.googleapis.com/fcm/send/fresh", since: Now.AddSeconds(-1));
        var old = world.AddDevice(user.Id, "https://fcm.googleapis.com/fcm/send/old");
        world.Sender.Answers[fresh.Endpoint] = new Queue<PushDelivery>([PushDelivery.Gone, PushDelivery.Delivered]);
        world.Sender.Answers[old.Endpoint] = new Queue<PushDelivery>([PushDelivery.Gone]);

        Assert.Equal(new PushTestDto(true, false), await world.Test(user, fresh.Endpoint));
        Assert.Equal(new PushTestDto(false, true), await world.Test(user, old.Endpoint));
        Assert.Contains(fresh, world.Devices.All);
        Assert.DoesNotContain(old, world.Devices.All);
        Assert.Equal(Now, fresh.LastPushAt);
    }

    [Fact]
    public async Task Without_vapid_keys_nothing_goes_out_and_nothing_piles_up()
    {
        var world = new PushWorld();
        world.Sender.Configured = false;
        var player = Guid.NewGuid();
        world.AddDevice(world.Account(player), Endpoint);
        world.Raise(Alert.ForPlayer(player, AlertKind.TrainingCall, "training:1", "Entrenamiento", "Martes.", null, null, Now));

        var result = await world.Dispatch();

        Assert.Empty(world.Sender.Sent);
        Assert.Equal(1, result.Skipped);
        Assert.All(world.Queue.Alerts, a => Assert.NotNull(a.PushedAt));
    }
}
