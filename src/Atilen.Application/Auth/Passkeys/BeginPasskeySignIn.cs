using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;

namespace Atilen.Application.Auth.Passkeys;

// Entrar con huella o cara, sin email: el reto y las opciones para navigator.credentials.get(). El navegador ofrece las
// passkeys que tenga guardadas para esta web y la elegida dice de qué cuenta es.
public sealed record BeginPasskeySignInCommand : ICommand<PasskeyOptionsDto>;

internal sealed class BeginPasskeySignInHandler(IPasskeys passkeys) : ICommandHandler<BeginPasskeySignInCommand, PasskeyOptionsDto>
{
    public async Task<PasskeyOptionsDto> Handle(BeginPasskeySignInCommand command, CancellationToken cancellationToken) =>
        (await passkeys.BeginSignInAsync(cancellationToken)).ToDto();
}
