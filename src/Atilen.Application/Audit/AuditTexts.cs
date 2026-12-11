using Atilen.Domain.Audit;

namespace Atilen.Application.Audit;

// Cómo se llama cada acción y cada autor en el visor, y en qué grupo sale en el filtro.
public static class AuditTexts
{
    private const string Admin = "Administración";
    private const string Account = "Cuentas";
    private const string Licenses = "Licencias";
    private const string Passes = "Pases y cobros";
    private const string Club = "Club";

    private static readonly Dictionary<AuditAction, (string Label, string Group)> Actions = new()
    {
        [AuditAction.AdminChange] = ("Cambio del administrador", Admin),
        [AuditAction.AdminSignIn] = ("Entrada del administrador", Admin),
        [AuditAction.AdminSignInFailed] = ("Entrada fallida del administrador", Admin),
        [AuditAction.PasswordChanged] = ("Contraseña cambiada", Account),
        [AuditAction.PasswordReset] = ("Contraseña nueva por correo", Account),
        [AuditAction.DataExported] = ("Descarga de sus datos", Account),
        [AuditAction.DeletionRequested] = ("Baja pedida", Account),
        [AuditAction.DeletionCancelled] = ("Baja cancelada", Account),
        [AuditAction.AccountDeleted] = ("Cuenta borrada", Account),
        [AuditAction.PasskeyAdded] = ("Huella o cara añadida", Account),
        [AuditAction.PasskeyRemoved] = ("Huella o cara quitada", Account),
        [AuditAction.LicenseCheckoutStarted] = ("Pago de licencia empezado", Licenses),
        [AuditAction.LicensePaid] = ("Licencia pagada", Licenses),
        [AuditAction.LicensePaymentFailed] = ("Cobro de licencia fallido", Licenses),
        [AuditAction.LicenseRenewalChanged] = ("Renovación cambiada", Licenses),
        [AuditAction.LicenseRenewalCancelled] = ("Renovación cancelada", Licenses),
        [AuditAction.LicenseRenewalResumed] = ("Renovación reactivada", Licenses),
        [AuditAction.LicenseAddOnsChanged] = ("Técnicos o espacio de la licencia", Licenses),
        [AuditAction.PassGiven] = ("Pase dado", Passes),
        [AuditAction.PassRevoked] = ("Pase retirado", Passes),
        [AuditAction.PassRedeemed] = ("Pase canjeado", Passes),
        [AuditAction.PassRequestApproved] = ("Solicitud de pase aceptada", Passes),
        [AuditAction.PassRequestRejected] = ("Solicitud de pase rechazada", Passes),
        [AuditAction.PassPricesChanged] = ("Precios de los pases", Passes),
        [AuditAction.PayoutRequested] = ("Cobro del saldo pedido", Passes),
        [AuditAction.PayoutAccountStarted] = ("Alta de la cuenta de cobro", Passes),
        [AuditAction.AppointmentCreated] = ("Nombramiento", Club),
        [AuditAction.AppointmentChanged] = ("Nombramiento cambiado", Club),
        [AuditAction.AppointmentEnded] = ("Nombramiento terminado", Club),
        [AuditAction.AppointmentRedeemed] = ("Nombramiento aceptado", Club),
        [AuditAction.ClubTeamAdded] = ("Equipo añadido al club", Club),
        [AuditAction.ClubTeamRemoved] = ("Equipo quitado del club", Club),
    };

    public static string Label(AuditAction action) => Actions.TryGetValue(action, out var text) ? text.Label : action.ToString();

    public static string Group(AuditAction action) => Actions.TryGetValue(action, out var text) ? text.Group : Admin;

    public static IEnumerable<AuditAction> All => Enum.GetValues<AuditAction>();

    public static string Label(AuditActorKind kind) => kind switch
    {
        AuditActorKind.Admin => "Administración",
        AuditActorKind.Club => "Club",
        AuditActorKind.Coach => "Técnico",
        AuditActorKind.Player => "Jugador",
        _ => "Plataforma",
    };
}
