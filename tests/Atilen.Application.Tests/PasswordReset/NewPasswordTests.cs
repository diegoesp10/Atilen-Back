using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Auth.PasswordReset;
using Atilen.Application.Presence;
using Atilen.Domain.Audit;
using Atilen.Domain.Common.Errors;
using Atilen.Infrastructure.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using static Atilen.Application.Tests.PasswordReset.PasswordResetFixture;

namespace Atilen.Application.Tests.PasswordReset;

// La contraseña nueva: cierra las sesiones, sigue las reglas del registro y solo pasa con el enlace de su cuenta.
public class NewPasswordTests
{
    [Fact]
    public async Task The_new_password_closes_every_session_and_the_owner_is_told_by_email()
    {
        var userId = Guid.NewGuid();
        var identity = Stub<IIdentityService>((name, args) => name switch
        {
            nameof(IIdentityService.ResetPasswordAsync) => Task.FromResult(new PasswordResetDone(userId, "pelayo@example.com")),
            _ => throw new NotSupportedException(name),
        });
        var sessions = new TestAuthSessions();
        var open = await sessions.OpenAsync(userId, persistent: true, default);
        var clock = new FakeTimeProvider(Now);
        var presence = new PresenceBoard(clock);
        presence.Touch("sesion-1", userId, AccountType.Player, "pelayo@example.com", "/", "Chrome", null);
        var outbox = new FakeOutbox();
        var audit = new RecordedAudit(clock);
        var handler = new ResetPasswordHandler(identity, sessions, presence, outbox, audit, new NoSaves(), clock, NullLogger<ResetPasswordHandler>.Instance);

        Assert.True(await handler.Handle(new ResetPasswordCommand("token", "Nube#Cobre83Ri", "Nube#Cobre83Ri"), default));

        Assert.Equal([userId], sessions.ClosedAll);
        Assert.Equal([SessionsClosedBy.PasswordReset], sessions.ClosedAllReasons);
        Assert.False(sessions.All[open.SessionId].Open);
        Assert.Equal(0, presence.Overview(null).Online);
        var notice = Assert.Single(outbox.Sent);
        Assert.Equal("Tu contraseña de Atilen ha cambiado", notice.Subject);
        Assert.Contains("2 de diciembre a las 11:00", notice.Text);
        Assert.Contains("https://atilen.test/recuperar-contrasena", notice.Text);
        var entry = Assert.Single(audit.Entries);
        Assert.Equal((AuditAction.PasswordReset, (Guid?)userId), (entry.Action, entry.ActorUserId));
    }

    [Fact]
    public void The_new_password_follows_the_registration_rules_and_is_typed_twice()
    {
        var validator = new ResetPasswordValidator();
        var mismatch = validator.Validate(new ResetPasswordCommand("token", "Nube#Cobre83Ri", "Nube#Cobre83Rl"));
        Assert.Equal((nameof(ResetPasswordCommand.ConfirmNewPassword), ErrorCode.AuthPasswordMismatch), (Assert.Single(mismatch.Errors).PropertyName, mismatch.Errors[0].ErrorCode));
        Assert.Contains(validator.Validate(new ResetPasswordCommand("token", "Ab1!x", "Ab1!x")).Errors, e => e.ErrorCode == ErrorCode.AuthPasswordTooShort);
        Assert.Contains(validator.Validate(new ResetPasswordCommand("", "Nube#Cobre83Ri", "Nube#Cobre83Ri")).Errors, e => e.PropertyName == nameof(ResetPasswordCommand.Token));
        Assert.True(validator.Validate(new ResetPasswordCommand("token", "Nube#Cobre83Ri", "Nube#Cobre83Ri")).IsValid);
    }

    [Fact]
    public void The_link_carries_the_account_and_the_identity_token_and_nothing_else_passes()
    {
        var userId = Guid.NewGuid();
        var identityToken = Convert.ToBase64String(Enumerable.Range(0, 180).Select(i => (byte)i).ToArray());

        var link = PasswordResetTokens.Encode(userId, identityToken);
        Assert.DoesNotContain('+', link);
        Assert.DoesNotContain('/', link);
        Assert.DoesNotContain('=', link);
        Assert.True(PasswordResetTokens.TryDecode(link, out var decodedUser, out var decodedToken));
        Assert.Equal((userId, identityToken), (decodedUser, decodedToken));

        Assert.False(PasswordResetTokens.TryDecode(null, out _, out _));
        Assert.False(PasswordResetTokens.TryDecode("", out _, out _));
        Assert.False(PasswordResetTokens.TryDecode("esto no es un enlace", out _, out _));
        Assert.False(PasswordResetTokens.TryDecode("AAAA", out _, out _));
        Assert.False(PasswordResetTokens.TryDecode(new string('A', PasswordResetToken.MaxLength + 4), out _, out _));
    }
}
