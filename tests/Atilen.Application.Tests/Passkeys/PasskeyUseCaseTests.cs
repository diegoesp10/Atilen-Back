using System.Text.Json;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Auth.Passkeys;
using Atilen.Application.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Players;
using Atilen.Infrastructure.Identity;
using Microsoft.Extensions.Caching.Memory;
using static Atilen.Infrastructure.Identity.PasskeyChallenges;

namespace Atilen.Application.Tests.Passkeys;

// Lo que deciden los casos de uso de las passkeys sin tocar la base: quién puede tenerlas, el máximo, los retos de un
// solo uso y lo que se acepta del navegador. El recorrido entero con WebAuthn de verdad está en Atilen.Api.Tests
// (Auth/PasskeyTests).
public class PasskeyUseCaseTests
{
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly Account PlayerAccount = new(PlayerId: Guid.NewGuid(), UserId: UserId, Type: AccountType.Player);

    [Fact]
    public async Task The_admin_and_anonymous_visitors_have_no_passkeys()
    {
        var admin = new Account(UserId: Guid.NewGuid(), Admin: true);
        var forbidden = await Assert.ThrowsAsync<ForbiddenException>(() => Begin(admin).Handle(new BeginPasskeyRegistrationCommand("x"), default));
        Assert.Equal(ErrorCode.AuthAdminReadOnly, forbidden.Code);
        await Assert.ThrowsAsync<UnauthenticatedException>(() => new ListPasskeysHandler(new Anonymous(), Stub<IPasskeys>()).Handle(new ListPasskeysQuery(), default));
    }

    [Fact]
    public async Task A_full_account_cannot_start_another_registration()
    {
        var handler = Begin(PlayerAccount, passkeys: Stub<IPasskeys>((method, _) => method switch
        {
            nameof(IPasskeys.CountAsync) => Task.FromResult(PasskeyPolicy.MaxPerAccount),
            _ => throw new NotSupportedException(method),
        }));

        var full = await Assert.ThrowsAsync<ConflictException>(() => handler.Handle(new BeginPasskeyRegistrationCommand("Lince-Verde-47"), default));
        Assert.Equal(ErrorCode.AuthPasskeyLimit, full.Code);
    }

    // El dispositivo enseña el nombre del perfil al elegir cuenta, y el email aparte.
    [Fact]
    public async Task The_registration_shows_the_profile_name_on_the_device()
    {
        object?[]? started = null;
        var passkeys = Stub<IPasskeys>((method, args) =>
        {
            switch (method)
            {
                case nameof(IPasskeys.CountAsync): return Task.FromResult(1);
                case nameof(IPasskeys.BeginRegistrationAsync):
                    started = args;
                    return Task.FromResult(new PasskeyCeremony("reto", """{"challenge":"abc"}"""));
                default: throw new NotSupportedException(method);
            }
        });
        var players = Stub<IPlayerStore>((method, _) => method == nameof(IPlayerStore.GetByUserIdAsync)
            ? Task.FromResult<Player?>(Player.Register(UserId, "Ana Pérez", Position.Forward, new DateOnly(2000, 1, 1), DateTimeOffset.UtcNow))
            : throw new NotSupportedException(method));

        var options = await Begin(PlayerAccount, passkeys, players).Handle(new BeginPasskeyRegistrationCommand("Lince-Verde-47"), default);

        Assert.Equal("reto", options.ChallengeId);
        Assert.Equal("abc", options.Options.GetProperty("challenge").GetString());
        Assert.Equal(new object?[] { UserId, "ana@club.test", "Ana Pérez" }, started![..3]);
    }

    [Fact]
    public async Task A_signature_of_no_account_that_may_sign_in_this_way_is_refused()
    {
        var signIn = new CompletePasskeySignInCommand("reto", Json("{}"));
        var unknown = new CompletePasskeySignInHandler(Stub<IPasskeys>((_, _) => Task.FromResult<Guid?>(null)), Stub<IIdentityService>(), null!);
        Assert.Equal(ErrorCode.AuthPasskeyInvalid, (await Assert.ThrowsAsync<InvalidCredentialsException>(() => unknown.Handle(signIn, default))).Code);

        // La firma cuadra, pero la cuenta no puede entrar sin contraseña (sin verificar o el administrador).
        var refused = new CompletePasskeySignInHandler(
            Stub<IPasskeys>((_, _) => Task.FromResult<Guid?>(UserId)),
            Stub<IIdentityService>((method, _) => method == nameof(IIdentityService.AllowPasswordlessSignInAsync)
                ? Task.FromResult<string?>(null)
                : throw new NotSupportedException(method)),
            null!);
        Assert.Equal(ErrorCode.AuthPasskeyInvalid, (await Assert.ThrowsAsync<InvalidCredentialsException>(() => refused.Handle(signIn, default))).Code);
    }

    [Fact]
    public void Only_a_json_object_of_a_reasonable_size_is_taken_from_the_browser()
    {
        var validator = new CompletePasskeyRegistrationValidator();
        Assert.True(validator.Validate(new CompletePasskeyRegistrationCommand("reto", Json("""{"id":"x"}"""), "iPhone")).IsValid);
        Assert.False(validator.Validate(new CompletePasskeyRegistrationCommand("reto", Json("[1]"))).IsValid);
        Assert.False(validator.Validate(new CompletePasskeyRegistrationCommand("reto", Json($$"""{"id":"{{new string('a', PasskeyPolicy.CredentialMaxLength)}}"}"""))).IsValid);
        Assert.False(validator.Validate(new CompletePasskeyRegistrationCommand("", Json("{}"))).IsValid);
        Assert.False(validator.Validate(new CompletePasskeyRegistrationCommand("reto", Json("{}"), new string('n', PasskeyPolicy.NameMaxLength + 1))).IsValid);
        Assert.False(new CompletePasskeySignInValidator().Validate(new CompletePasskeySignInCommand(new string('r', 65), Json("{}"))).IsValid);
    }

    [Theory]
    [InlineData(null, PasskeyPolicy.DefaultName)]
    [InlineData("   ", PasskeyPolicy.DefaultName)]
    [InlineData("  iPhone de Ana ", "iPhone de Ana")]
    public void A_device_without_a_name_gets_the_default_one(string? name, string expected) =>
        Assert.Equal(expected, PasskeyPolicy.CleanName(name));

    // El estado del reto no sale del servidor, vale una sola vez y solo para lo que se pidió.
    [Fact]
    public void A_challenge_is_used_once_and_only_for_what_and_whom_it_was_issued()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var challenges = new PasskeyChallenges(cache);

        var signIn = challenges.Issue(Purpose.SignIn, null, "estado-entrada");
        Assert.Equal(48, signIn.Length);
        Assert.Null(challenges.Take(Purpose.Registration, null, signIn));
        Assert.Null(challenges.Take(Purpose.SignIn, null, signIn));

        var registration = challenges.Issue(Purpose.Registration, UserId, "estado-alta");
        Assert.Null(challenges.Take(Purpose.Registration, Guid.NewGuid(), registration));
        Assert.Null(challenges.Take(Purpose.Registration, UserId, registration));

        var good = challenges.Issue(Purpose.Registration, UserId, "estado-alta");
        Assert.Equal("estado-alta", challenges.Take(Purpose.Registration, UserId, good));
        Assert.Null(challenges.Take(Purpose.Registration, UserId, good));
        Assert.Null(challenges.Take(Purpose.SignIn, null, "corto"));
    }

    // El dominio de las passkeys: solo el nombre de la web; vacío, el de cada petición.
    [Theory]
    [InlineData(null, true, null)]
    [InlineData(" ", true, null)]
    [InlineData("Atilen.com", true, "atilen.com")]
    [InlineData("localhost", true, "localhost")]
    [InlineData("https://atilen.com", false, null)]
    [InlineData("atilen.com:443", false, null)]
    [InlineData("127.0.0.1", false, null)]
    public void The_passkey_domain_is_a_bare_host_name(string? configured, bool valid, string? domain)
    {
        var options = new PasskeyOptions { ServerDomain = configured };
        Assert.Equal(valid, options.IsValid);
        if (valid) Assert.Equal(domain, options.Domain);
    }

    private static BeginPasskeyRegistrationHandler Begin(ICurrentUser user, IPasskeys? passkeys = null, IPlayerStore? players = null) => new(
        user,
        Stub<IIdentityService>((method, _) => method == nameof(IIdentityService.ConfirmPasswordAsync)
            ? Task.FromResult("ana@club.test")
            : throw new NotSupportedException(method)),
        passkeys ?? Stub<IPasskeys>(),
        players ?? Stub<IPlayerStore>(),
        Stub<Domain.Coaches.ICoachStore>(),
        Stub<Domain.Clubs.IClubStore>());

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();
}
