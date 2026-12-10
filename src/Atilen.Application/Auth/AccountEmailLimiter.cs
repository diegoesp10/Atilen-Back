using Atilen.Application.Common;

namespace Atilen.Application.Auth;

// Lo más que se manda a una misma cuenta, lo pida quien lo pida: un enlace cada 2 minutos y 5 al día. Lo que pasa de ahí
// no se manda y la respuesta es la misma (no dice si la cuenta existe); así nadie llena el buzón de otro ni quema la
// reputación del remitente. Lo que puede pedir cada dirección IP lo limita aparte la API.
internal sealed class PasswordResetLimiter(TimeProvider clock) : AccountEmailLimiter(clock);

// Lo mismo para el correo que verifica la cuenta, con su propia cuenta de envíos: pedir uno no gasta los del otro.
internal sealed class VerificationLinkLimiter(TimeProvider clock) : AccountEmailLimiter(clock);

internal abstract class AccountEmailLimiter(TimeProvider clock) : PerAccountLimiter(clock, MinInterval, Window, MaxPerWindow)
{
    public static readonly TimeSpan MinInterval = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan Window = TimeSpan.FromDays(1);
    public const int MaxPerWindow = 5;
}
