using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Auth;
using Atilen.Application.Auth.PasswordReset;
using Atilen.Application.Common;
using Atilen.Domain.Common.Errors;
using Microsoft.Extensions.Logging.Abstractions;
using static Atilen.Application.Tests.PasswordReset.PasswordResetFixture;

namespace Atilen.Application.Tests.PasswordReset;

// Pedir el enlace para cambiar la contraseña: la misma respuesta exista o no la cuenta y sus límites.
public class ResetRequestTests
{
    [Fact]
    public async Task Asking_for_the_link_answers_the_same_whether_the_account_exists_or_not()
    {
        var known = Guid.NewGuid();
        var identity = Stub<IIdentityService>((name, args) => name switch
        {
            nameof(IIdentityService.CreatePasswordResetAsync) => Task.FromResult((string)args![0]! == "pelayo@example.com"
                ? new PasswordResetTicket(known, "pelayo@example.com", "token-del-enlace")
                : null),
            _ => throw new NotSupportedException(name),
        });
        var outbox = new FakeOutbox();
        var handler = new RequestPasswordResetHandler(identity, outbox, new PasswordResetLimiter(new FakeTimeProvider(Now)), NullLogger<RequestPasswordResetHandler>.Instance);

        Assert.True(await handler.Handle(new RequestPasswordResetCommand("nadie@example.com"), default));
        Assert.Empty(outbox.Sent);

        Assert.True(await handler.Handle(new RequestPasswordResetCommand("  pelayo@example.com "), default));
        var email = Assert.Single(outbox.Sent);
        Assert.Equal("pelayo@example.com", email.To);
        Assert.Contains("https://atilen.test/contrasena-nueva#token-del-enlace", email.Text);
        Assert.Contains("href=\"https://atilen.test/contrasena-nueva#token-del-enlace\"", email.Html);
        Assert.Contains("1 hora", email.Text);
    }

    [Fact]
    public async Task Without_email_configured_nobody_is_told_the_link_is_on_its_way()
    {
        var identity = Stub<IIdentityService>((name, _) => throw new InvalidOperationException("No debería buscar la cuenta"));
        var handler = new RequestPasswordResetHandler(identity, new FakeOutbox(available: false), new PasswordResetLimiter(new FakeTimeProvider(Now)), NullLogger<RequestPasswordResetHandler>.Instance);

        var unavailable = await Assert.ThrowsAsync<ServiceUnavailableException>(() => handler.Handle(new RequestPasswordResetCommand("pelayo@example.com"), default));
        Assert.Equal(ErrorCode.EmailUnavailable, unavailable.Code);
    }

    [Fact]
    public void One_account_gets_at_most_one_link_every_two_minutes_and_five_a_day()
    {
        var clock = new FakeTimeProvider(Now);
        var limiter = new PasswordResetLimiter(clock);
        var account = Guid.NewGuid();

        Assert.True(limiter.TryAcquire(account));
        Assert.False(limiter.TryAcquire(account));
        Assert.True(limiter.TryAcquire(Guid.NewGuid()));

        for (var i = 1; i < PasswordResetLimiter.MaxPerWindow; i++)
        {
            clock.Advance(PasswordResetLimiter.MinInterval);
            Assert.True(limiter.TryAcquire(account));
        }
        clock.Advance(TimeSpan.FromHours(1));
        Assert.False(limiter.TryAcquire(account));

        clock.Advance(PasswordResetLimiter.Window);
        Assert.True(limiter.TryAcquire(account));
    }
}
