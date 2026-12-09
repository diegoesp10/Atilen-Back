using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Push;
using static Atilen.Application.Tests.PushNotifications.PushWorld;

namespace Atilen.Application.Tests.PushNotifications;

// La suscripción de cada navegador: dirección y claves, su secreto, otra cuenta en el mismo navegador y los rechazos.
public class PushSubscriptionTests
{
    [Fact]
    public void A_subscription_needs_an_https_address_and_the_browser_keys()
    {
        var user = Guid.NewGuid();
        Assert.Equal(ErrorCode.PushSubscriptionInvalid,
            Assert.Throws<DomainException>(() => PushDevice.Subscribe(user, "http://fcm.googleapis.com/x", PublicKey(), Secret(), null, Now)).Code);
        Assert.Equal(ErrorCode.PushSubscriptionInvalid,
            Assert.Throws<DomainException>(() => PushDevice.Subscribe(user, Endpoint, Secret(), Secret(), null, Now)).Code);
        Assert.Equal(ErrorCode.PushSubscriptionInvalid,
            Assert.Throws<DomainException>(() => PushDevice.Subscribe(user, Endpoint, PublicKey(), PublicKey(), null, Now)).Code);

        var device = PushDevice.Subscribe(user, Endpoint, PublicKey() + "=", Secret(), "  Safari\u0007 en iPhone ", Now);
        Assert.Equal("Safari en iPhone", device.Label);
        Assert.DoesNotContain("=", device.P256dh);
        Assert.Equal("Navegador", PushDevice.Subscribe(user, Endpoint, PublicKey(), Secret(), null, Now).Label);
    }

    [Fact]
    public void Only_the_browser_knows_the_secret_of_its_subscription()
    {
        var secret = Secret();
        var device = Device(Guid.NewGuid(), auth: secret);

        Assert.True(device.HasSecret(secret));
        Assert.True(device.HasSecret(secret + "=="));
        Assert.False(device.HasSecret(Secret()));
        Assert.False(device.HasSecret(null));
    }

    [Fact]
    public void Another_account_taking_the_browser_counts_as_a_new_device()
    {
        var first = Guid.NewGuid();
        var device = Device(first, since: Now);
        device.Delivered(Now);
        var later = Now.AddDays(3);

        device.Relink(first, PublicKey(), Secret(), null, later);
        Assert.Equal(Now, device.CreatedAt);
        Assert.Equal("Chrome en Windows", device.Label);

        var second = Guid.NewGuid();
        device.Relink(second, PublicKey(), Secret(), "Chrome en Android", later);
        Assert.Equal(second, device.UserId);
        Assert.Equal(later, device.CreatedAt);
        Assert.Null(device.LastPushAt);
    }

    [Fact]
    public void Five_rejections_in_a_row_give_the_device_up()
    {
        var device = Device(Guid.NewGuid());
        for (var i = 1; i < PushDevice.MaxFailures; i++) Assert.False(device.Rejected());
        device.Delivered(Now);
        for (var i = 1; i < PushDevice.MaxFailures; i++) Assert.False(device.Rejected());
        Assert.True(device.Rejected());
    }
}
