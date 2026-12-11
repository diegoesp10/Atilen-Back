using System.ComponentModel;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using FluentValidation;

namespace Atilen.Application.Auth.Login;

public sealed record LoginCommand(
    [property: Description("Email con el que te diste de alta.")]
    string Email,
    [property: Description("Contraseña.")]
    string Password,
    [property: Description("Mantener la sesión iniciada en este navegador (Jwt:RefreshDays sin usarla); false: se cierra al cerrar el navegador o tras Jwt:SessionHours sin usarla.")]
    bool RememberMe = true) : ICommand<AuthResponse>;

internal sealed class LoginValidator : AbstractValidator<LoginCommand>
{
    public LoginValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress();
        RuleFor(x => x.Password).NotEmpty().MaximumLength(PasswordPolicy.MaxLength);
    }
}

internal sealed class LoginHandler(IIdentityService identity, AccountSignIn signIn) : ICommandHandler<LoginCommand, AuthResponse>
{
    public async Task<AuthResponse> Handle(LoginCommand command, CancellationToken cancellationToken)
    {
        var email = command.Email.Trim();

        var userId = await identity.ValidateCredentialsAsync(email, command.Password, cancellationToken)
            ?? throw new InvalidCredentialsException();

        return await signIn.OpenAsync(userId, email, command.RememberMe, cancellationToken);
    }
}
