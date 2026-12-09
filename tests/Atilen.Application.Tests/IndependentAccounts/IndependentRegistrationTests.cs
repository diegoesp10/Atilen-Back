using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Auth.Register;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Licensing;
using Atilen.Domain.Players;

namespace Atilen.Application.Tests.IndependentAccounts;

// El registro sin club: sin código, con nombre (y posición el jugador) y la prueba de la licencia individual.
public class IndependentRegistrationTests : IndependentAccountTestBase
{
    [Fact]
    public void Without_club_there_is_no_code_but_a_name_and_for_players_a_position()
    {
        var validator = new RegisterValidator();

        Assert.Contains(validator.Validate(Register(AccountType.Club, "CD Vallobín")).Errors, e => e.ErrorCode == ErrorCode.AuthIndependentNotForClubs);
        Assert.Contains(validator.Validate(Register(AccountType.Player, "Pelayo Fernández")).Errors, e => e.ErrorCode == ErrorCode.AuthPositionRequired);
        Assert.Contains(validator.Validate(Register(AccountType.Player, null, Position.Forward)).Errors, e => e.PropertyName == nameof(RegisterCommand.DisplayName));
        Assert.Contains(validator.Validate(Register(AccountType.Coach, " ")).Errors, e => e.PropertyName == nameof(RegisterCommand.DisplayName));
        Assert.True(validator.Validate(Register(AccountType.Player, "Pelayo Fernández", Position.Forward)).IsValid);
        Assert.True(validator.Validate(Register(AccountType.Coach, "Marta Álvarez")).IsValid);

        // Con club, el código sigue siendo obligatorio.
        Assert.Contains(validator.Validate(Register(AccountType.Coach, "Marta Álvarez") with { Independent = false }).Errors,
            e => e.ErrorCode == ErrorCode.AuthAccessCodeRequired);
        Assert.Contains(validator.Validate(Register(AccountType.Player, "Pelayo Fernández", Position.Forward) with { Independent = false }).Errors,
            e => e.ErrorCode == ErrorCode.AuthInviteCodeRequired);
    }

    [Fact]
    public async Task A_coach_without_club_registers_with_the_trial_of_the_individual_license_in_one_save()
    {
        var f = new Registration();

        var response = await f.Handler().Handle(Register(AccountType.Coach, " Marta Álvarez "), default);

        var coach = Assert.Single(f.Coaches);
        Assert.Equal("Marta Álvarez", coach.DisplayName);
        Assert.Equal((LicenseHolder.Coach, coach.Id), Assert.Single(f.Trials));
        Assert.Equal(1, f.Saves);
        Assert.True(response.Account.Independent);
        Assert.Empty(response.Account.Coach!.Squads);
    }

    [Fact]
    public async Task A_player_without_club_registers_with_name_and_position_and_no_squad()
    {
        var f = new Registration();

        var response = await f.Handler().Handle(Register(AccountType.Player, "Pelayo Fernández", Position.Defender), default);

        var player = Assert.Single(f.Players);
        Assert.Equal("Pelayo Fernández", player.DisplayName);
        Assert.Equal(Position.Defender, player.Position);
        Assert.Equal((LicenseHolder.Player, player.Id), Assert.Single(f.Trials));
        Assert.Equal(1, f.Saves);
        Assert.True(response.Account.Independent);
        Assert.Null(response.Account.Player!.Squad);
    }

    private static RegisterCommand Register(AccountType type, string? name, Position? position = null) =>
        new("nuevo@example.com", "Prueba1234!", "Prueba1234!", name, type, position, null, null, Independent: true);
}
