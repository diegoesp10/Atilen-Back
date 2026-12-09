using System.Security.Claims;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Auth;
using Atilen.Application.Auth.PasswordReset;
using Atilen.Application.Common;
using Atilen.Domain.Common.Errors;
using FluentValidation;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Atilen.Application.Tests.PasswordReset;

// El enlace de la identidad: sirve una vez y dentro de la hora, desbloquea la cuenta y no vale para lo que no es.
public class ResetLinkTests
{
    private const string Strong = "Lince-Verde-47";

    [LocalSqlFact]
    public async Task The_link_works_once_within_the_hour_unlocks_the_account_and_ends_the_old_sessions()
    {
        await using var fixture = await PasswordResetFixture.CreateAsync(TimeSpan.FromHours(1));
        var identity = fixture.Identity;
        var userId = await fixture.RegisterAsync("pelayo.ruiz@example.com", Strong);
        var oldStamp = await identity.GetSessionStampAsync(userId, default);

        Assert.Null(await identity.CreatePasswordResetAsync("nadie@example.com", default));
        var ticket = await identity.CreatePasswordResetAsync("pelayo.ruiz@example.com", default);
        Assert.NotNull(ticket);
        Assert.Equal((userId, "pelayo.ruiz@example.com"), (ticket.UserId, ticket.Email));
        Assert.True(ticket.Token.Length < PasswordResetToken.MaxLength);
        Assert.Equal("pelayo.ruiz@example.com", await identity.CheckPasswordResetAsync(ticket.Token, default));
        Assert.Null(await identity.CheckPasswordResetAsync(ticket.Token[..^4] + "AAAA", default));
        Assert.Null(await identity.CheckPasswordResetAsync("esto no es un enlace", default));

        // Cinco fallos dejan la cuenta bloqueada; la contraseña nueva la desbloquea.
        for (var i = 0; i < PasswordPolicy.MaxFailedAttempts - 1; i++)
            await identity.ValidateCredentialsAsync("pelayo.ruiz@example.com", "Mala-Clave-" + i, default);
        await Assert.ThrowsAsync<InvalidCredentialsException>(() => identity.ValidateCredentialsAsync("pelayo.ruiz@example.com", "Mala-Clave-9", default));

        // Una contraseña que no cumple las reglas no gasta el enlace.
        var weak = await Assert.ThrowsAsync<ValidationException>(() => identity.ResetPasswordAsync(ticket.Token, "futbol2026", default));
        Assert.Contains(weak.Errors, e => e.PropertyName == "newPassword" && e.ErrorCode == ErrorCode.IdentityPasswordRequiresUpper);
        fixture.EndRequest();
        Assert.Equal("pelayo.ruiz@example.com", await identity.CheckPasswordResetAsync(ticket.Token, default));

        var done = await identity.ResetPasswordAsync(ticket.Token, "Nube#Cobre83Ri", default);
        Assert.Equal((userId, "pelayo.ruiz@example.com"), (done.UserId, done.Email));
        Assert.Equal(userId, await identity.ValidateCredentialsAsync("pelayo.ruiz@example.com", "Nube#Cobre83Ri", default));
        Assert.Null(await identity.ValidateCredentialsAsync("pelayo.ruiz@example.com", Strong, default));
        Assert.Equal(fixture.Clock.GetUtcNow(), (await identity.GetPasswordStateAsync(userId, default)).ChangedAt);
        Assert.False(await fixture.Sessions.IsCurrentAsync(Principal(userId, oldStamp), default));

        // Gastado: ni se comprueba ni vuelve a servir.
        Assert.Null(await identity.CheckPasswordResetAsync(ticket.Token, default));
        var used = await Assert.ThrowsAsync<ConflictException>(() => identity.ResetPasswordAsync(ticket.Token, "tRen.de.Vigo_2031", default));
        Assert.Equal(ErrorCode.AuthResetLinkInvalid, used.Code);

        // Dos enlaces pedidos seguidos: el primero que se usa deja sin valor al otro.
        var first = await identity.CreatePasswordResetAsync("pelayo.ruiz@example.com", default);
        var second = await identity.CreatePasswordResetAsync("pelayo.ruiz@example.com", default);
        await identity.ResetPasswordAsync(second!.Token, "tRen.de.Vigo_2031", default);
        Assert.Null(await identity.CheckPasswordResetAsync(first!.Token, default));
    }

    [LocalSqlFact]
    public async Task Unfinished_registrations_and_the_administrator_cannot_recover_the_password_by_email()
    {
        await using var fixture = await PasswordResetFixture.CreateAsync(TimeSpan.FromHours(1));
        await fixture.Identity.CreateUserAsync("alta.cortada@example.com", Strong, default);
        Assert.Null(await fixture.Identity.CreatePasswordResetAsync("alta.cortada@example.com", default));

        var adminId = await fixture.RegisterAsync("admin@example.com", Strong);
        await fixture.MakeAdminAsync(adminId);
        Assert.Null(await fixture.Identity.CreatePasswordResetAsync("admin@example.com", default));
    }

    [LocalSqlFact]
    public async Task The_verification_link_confirms_its_account_and_the_password_link_does_not()
    {
        await using var fixture = await PasswordResetFixture.CreateAsync(TimeSpan.FromHours(1));
        var userId = await fixture.RegisterAsync("pelayo.ruiz@example.com", Strong);
        var adminId = await fixture.RegisterAsync("admin@example.com", Strong);
        await fixture.MakeAdminAsync(adminId);
        Assert.Null(await fixture.Identity.CreateVerificationLinkAsync(adminId, default));

        var ticket = await fixture.Identity.CreateVerificationLinkAsync(userId, default);
        Assert.NotNull(ticket);
        Assert.Equal((userId, "pelayo.ruiz@example.com"), (ticket.UserId, ticket.Email));
        Assert.True(ticket.Token.Length < PasswordResetToken.MaxLength);

        Assert.Null(await fixture.Identity.ConfirmVerificationLinkAsync(ticket.Token[..^4] + "AAAA", default));
        Assert.Null(await fixture.Identity.ConfirmVerificationLinkAsync("esto no es un enlace", default));
        var reset = await fixture.Identity.CreatePasswordResetAsync("pelayo.ruiz@example.com", default);
        Assert.Null(await fixture.Identity.ConfirmVerificationLinkAsync(reset!.Token, default));
        Assert.Null(await fixture.Identity.CheckPasswordResetAsync(ticket.Token, default));

        Assert.Equal(userId, await fixture.Identity.ConfirmVerificationLinkAsync(ticket.Token, default));
        Assert.True((await fixture.Users.FindByIdAsync(userId.ToString()))!.EmailConfirmed);
        // Se puede volver a abrir mientras no caduque (la cuenta ya está verificada y conserva su fecha).
        Assert.Equal(userId, await fixture.Identity.ConfirmVerificationLinkAsync(ticket.Token, default));
    }

    [LocalSqlFact]
    public async Task An_expired_link_no_longer_works()
    {
        await using var fixture = await PasswordResetFixture.CreateAsync(TimeSpan.FromSeconds(-1));
        await fixture.RegisterAsync("caducado@example.com", Strong);
        var ticket = await fixture.Identity.CreatePasswordResetAsync("caducado@example.com", default);

        Assert.Null(await fixture.Identity.CheckPasswordResetAsync(ticket!.Token, default));
        var expired = await Assert.ThrowsAsync<ConflictException>(() => fixture.Identity.ResetPasswordAsync(ticket.Token, "Nube#Cobre83Ri", default));
        Assert.Equal(ErrorCode.AuthResetLinkInvalid, expired.Code);
    }

    private static ClaimsPrincipal Principal(Guid userId, string stamp) => new(new ClaimsIdentity(
    [
        new Claim(JwtRegisteredClaimNames.Sub, userId.ToString()),
        new Claim(AuthClaims.SessionStamp, stamp),
    ], "test"));
}
