using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Common;
using Atilen.Application.Push;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Microsoft.Extensions.Options;
using static Atilen.Application.Tests.PushNotifications.PushWorld;

namespace Atilen.Application.Tests.PushNotifications;

// Suscribirse, entrar con otra cuenta en el mismo navegador y darse de baja al salir.
public class PushDeviceTests
{
    [Fact]
    public async Task Subscribing_only_to_allowed_services_and_never_taking_a_subscription_without_its_secret()
    {
        var world = new PushWorld();
        var user = Guid.NewGuid();
        var current = new User(user, AccountType.Player);

        await Assert.ThrowsAsync<DomainException>(() => world.Subscribe(current, "https://push.example.org/x", Secret()));

        var secret = Secret();
        var settings = await world.Subscribe(current, Endpoint, secret);
        Assert.Single(settings.Devices);
        Assert.Equal(PushKinds.For(AccountType.Player).Count, settings.Kinds.Count);

        var thief = new User(Guid.NewGuid(), AccountType.Player);
        var error = await Assert.ThrowsAsync<DomainException>(() => world.Subscribe(thief, Endpoint, Secret()));
        Assert.Equal(ErrorCode.PushSubscriptionInvalid, error.Code);

        // El mismo navegador, con su secreto, pasa a la otra cuenta.
        await world.Subscribe(thief, Endpoint, secret);
        Assert.Equal(thief.UserId, Assert.Single(world.Devices.All).UserId);
    }

    [Fact]
    public async Task Entering_with_another_account_releases_the_browser_of_the_previous_one()
    {
        var world = new PushWorld();
        var previous = Guid.NewGuid();
        var secret = Secret();
        var device = world.AddDevice(previous, Endpoint, secret);
        var check = new CheckPushDeviceHandler(new User(Guid.NewGuid(), AccountType.Coach), world.Devices, world.UnitOfWork);

        Assert.Equal(PushDeviceState.Unknown, (await check.Handle(new CheckPushDeviceCommand(Endpoint, Secret()), default)).State);
        Assert.Contains(device, world.Devices.All);
        Assert.Equal(PushDeviceState.Released, (await check.Handle(new CheckPushDeviceCommand(Endpoint, secret), default)).State);
        Assert.Empty(world.Devices.All);

        var mine = world.AddDevice(previous, Endpoint, secret);
        var own = new CheckPushDeviceHandler(new User(previous, AccountType.Player), world.Devices, world.UnitOfWork);
        var result = await own.Handle(new CheckPushDeviceCommand(Endpoint, secret), default);
        Assert.Equal(PushDeviceState.Mine, result.State);
        Assert.Equal(mine.Id, result.DeviceId);
    }

    [Fact]
    public async Task Leaving_unsubscribes_with_the_secret_and_the_administrator_has_no_notifications()
    {
        var world = new PushWorld();
        var secret = Secret();
        world.AddDevice(Guid.NewGuid(), Endpoint, secret);
        var unsubscribe = new UnsubscribePushHandler(world.Devices, world.UnitOfWork);

        Assert.False(await unsubscribe.Handle(new UnsubscribePushCommand(Endpoint, Secret()), default));
        Assert.True(await unsubscribe.Handle(new UnsubscribePushCommand(Endpoint, secret), default));
        Assert.Empty(world.Devices.All);

        var admin = new User(Guid.NewGuid(), null, Admin: true);
        await Assert.ThrowsAsync<ForbiddenException>(() =>
            new GetPushSettingsHandler(admin, world.Devices, world.Settings, world.Sender, Options.Create(new PushOptions())).Handle(new GetPushSettingsQuery(), default));
    }
}
