using Microsoft.Extensions.Options;

namespace Atilen.Infrastructure.Alerts;

// A quién se avisa por correo de lo que necesita al administrador (TT_ALERT_EMAIL): un trabajo que falla (también las
// copias de seguridad), un aviso de la pasarela que no se aplica y un cobro rechazado. Vacío, sin correo: todo queda
// igualmente en /jobs.
public sealed class AdminAlertOptions
{
    public const string SectionName = "Alerts";

    public string Email { get; set; } = "";
}

internal sealed class AdminAlertOptionsValidator : IValidateOptions<AdminAlertOptions>
{
    public ValidateOptionsResult Validate(string? name, AdminAlertOptions options) =>
        string.IsNullOrWhiteSpace(options.Email) || options.Email.Contains('@')
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail("Alerts:Email no es una dirección de correo");
}
