using System.ComponentModel;
using Atilen.Application.Videos;
using Atilen.Domain.Licensing;

namespace Atilen.Application.Licensing;

public sealed record LicensedTeamDto(
    Guid TeamId,
    string TeamName,
    string? TeamCrestUrl,
    Guid? SquadId,
    [property: Description("Técnicos de la temporada en este equipo (nombramientos vigentes o pendientes de canjear).")]
    int StaffCount);

public sealed record ClubLicenseDto(
    Guid ClubId,
    string ClubName,
    LicenseStatus Status,
    DateOnly TrialEndsOn,
    DateOnly? PaidUntil,
    [property: Description("Último día con acceso (fin de la prueba o de lo pagado).")]
    DateOnly ValidUntil,
    [property: Description("Días que quedan de acceso; 0 si ha caducado.")]
    int DaysLeft,
    [property: Description("true una vez contratada la licencia de club; antes, la prueba.")]
    bool Contracted,
    BillingInterval? Interval,
    [property: Description("true si la suscripción se renueva sola al acabar el periodo.")]
    bool AutoRenew,
    [property: Description("Cambio de facturación pedido para la próxima renovación.")]
    BillingInterval? NextInterval,
    [property: Description("Licencias de técnico contratadas: la bolsa del club para todos sus equipos.")]
    int StaffSeats,
    [property: Description("Técnicos que quedarán en la próxima renovación si se ha pedido reducirlos.")]
    int? NextStaffSeats,
    [property: Description("Técnicos que admite ahora la licencia: los de la prueba mientras no se ha contratado; después, los contratados.")]
    int StaffLimit,
    [property: Description("Técnicos con nombramiento vigente o pendiente de canjear en todos los equipos del club.")]
    int StaffInUse,
    [property: Description("Equipos que se pagan aparte en el periodo en curso: los del club menos el que lleva la licencia de club.")]
    int BilledTeams,
    [property: Description("Equipos que se pagarán aparte desde la próxima renovación si se ha quitado alguno.")]
    int? NextBilledTeams,
    [property: Description("Día del próximo cobro, si se renueva.")]
    DateOnly? RenewsOn,
    [property: Description("Importe del próximo cobro, si se renueva.")]
    int? RenewalPriceCents,
    [property: Description("Equipos que cubre la licencia (el primer equipo y sus filiales) con el cuerpo técnico de cada uno. Para un técnico o un jugador, solo los suyos.")]
    IReadOnlyList<LicensedTeamDto> Teams,
    [property: Description("Espacio de vídeo de los equipos del club: el de cada uno (lo incluido, sus ampliaciones y lo que ocupan sus vídeos) y el total.")]
    ClubStorageDto Storage);

public sealed record LicensePriceDto(int MonthlyPriceCents, int YearlyPriceCents);

// Licencia individual de un jugador o un entrenador: sus herramientas propias cuando no le cubre la de un club.
public sealed record IndividualLicenseDto(
    Guid LicenseId,
    [property: Description("Player (jugador) o Coach (entrenador).")]
    LicenseHolder Holder,
    string HolderName,
    LicenseStatus Status,
    DateOnly TrialEndsOn,
    DateOnly? PaidUntil,
    [property: Description("Último día con acceso (fin de la prueba o de lo pagado).")]
    DateOnly ValidUntil,
    [property: Description("Días que quedan de acceso; 0 si ha caducado.")]
    int DaysLeft,
    [property: Description("true una vez contratada; antes, la prueba.")]
    bool Contracted,
    BillingInterval? Interval,
    [property: Description("true si la suscripción se renueva sola al acabar el periodo.")]
    bool AutoRenew,
    [property: Description("Cambio de facturación pedido para la próxima renovación.")]
    BillingInterval? NextInterval,
    [property: Description("Día del próximo cobro, si se renueva.")]
    DateOnly? RenewsOn,
    [property: Description("Importe del próximo cobro, si se renueva.")]
    int? RenewalPriceCents,
    [property: Description("Precio de la licencia individual de esta cuenta, al mes y al año.")]
    LicensePriceDto Price,
    [property: Description("true si ahora le cubre la licencia de su club: no necesita la individual mientras siga en un equipo con licencia.")]
    bool CoveredByClub);

public sealed record LicensingCatalogDto(
    [property: Description("Licencia de club: todas las funciones para el club, con IncludedTeams equipos (cada uno de más se paga aparte, Team).")]
    LicensePriceDto Club,
    [property: Description("Cada licencia de técnico: una cuenta del cuerpo técnico en cualquiera de los equipos del club.")]
    LicensePriceDto StaffSeat,
    string Currency,
    [property: Description("Días de prueba, los mismos para un club y para la licencia individual.")]
    int TrialDays,
    [property: Description("Técnicos que admite la prueba.")]
    int TrialStaffSeats,
    [property: Description("Licencias de técnico que puede tener un club como mucho.")]
    int MaxStaffSeats,
    [property: Description("Días que se mantiene el acceso tras el fin de lo pagado mientras se cobra la renovación.")]
    int RenewalGraceDays,
    [property: Description("Pasarela de pago en uso; «mock» = pago simulado, sin cobro real.")]
    string Provider,
    [property: Description("Licencia individual de un jugador: sin club, su seguimiento de equipos y jugadores; con club o sin él, más jugadas destacadas (HighlightsPerAccount).")]
    LicensePriceDto IndividualPlayer,
    [property: Description("Licencia individual de un entrenador sin club: su biblioteca, su planificación, su seguimiento y la previa de los partidos.")]
    LicensePriceDto IndividualCoach,
    [property: Description("Cada ampliación del espacio de vídeo de un equipo (StoragePackGb más).")]
    LicensePriceDto StoragePack,
    [property: Description("GB de vídeo que incluye cada equipo, también durante la prueba (GB decimales, como los factura Cloudflare R2).")]
    int IncludedStorageGb,
    [property: Description("GB de cada ampliación del espacio.")]
    int StoragePackGb,
    [property: Description("Ampliaciones de espacio que puede tener cada equipo como mucho.")]
    int MaxStoragePacks,
    [property: Description("Jugadas destacadas que la licencia de club cubre a cada uno de sus jugadores a la vez.")]
    int HighlightsPerPlayer,
    [property: Description("Jugadas destacadas que puede tener el jugador con su licencia individual (y el cuerpo técnico).")]
    int HighlightsPerAccount,
    [property: Description("Cada equipo del club de más de los que lleva la licencia de club (IncludedTeams): con él va su propio espacio de vídeo (IncludedStorageGb).")]
    LicensePriceDto Team,
    [property: Description("Equipos que lleva la licencia de club sin pagarse aparte (el primero).")]
    int IncludedTeams);

public sealed record LicensingStatusDto(
    [property: Description("true si la cuenta pertenece a algún equipo con licencia vigente (prueba o pagada).")]
    bool Licensed,
    [property: Description("Licencias de los clubes de la cuenta (club: la suya; técnico o jugador: las de los clubes de sus equipos).")]
    IReadOnlyList<ClubLicenseDto> Licenses,
    LicensingCatalogDto Catalog,
    [property: Description("true si la cuenta puede usar sus herramientas propias (biblioteca, planificación, seguimiento y, el entrenador, la previa): por la licencia de su club o por la individual.")]
    bool AccountLicensed,
    [property: Description("Licencia individual del jugador o del entrenador: la que tiene o, si no le cubre la de ningún club, la prueba que estrena. null para clubes y para quien nunca la ha necesitado.")]
    IndividualLicenseDto? Individual);

public sealed record LicenseCheckoutDto(
    string SessionId,
    [property: Description("Página a la que llevar a quien paga. Con la pasarela simulada es una ruta del propio frontal.")]
    string Url,
    [property: Description("Club, Player o Coach: de quién es la licencia que se paga.")]
    LicenseHolder Holder,
    [property: Description("El club, o el jugador o el entrenador de la licencia individual.")]
    string HolderName,
    [property: Description("Equipos que cubre la licencia de club: el primer equipo y sus filiales (vacío en la individual).")]
    IReadOnlyList<string> TeamNames,
    BillingInterval Interval,
    [property: Description("Licencias de técnico que se contratan con la de club (0 en la individual).")]
    int StaffSeats,
    [property: Description("Lo que se cobra hoy (0 si aún queda prueba o periodo pagado).")]
    int AmountCents,
    [property: Description("Precio de cada periodo (mes o año): la licencia de club más los técnicos, los equipos y el espacio, o la individual.")]
    int PeriodPriceCents,
    [property: Description("Día del primer cobro.")]
    DateOnly FirstChargeOn,
    string Currency,
    string Provider,
    PaymentStatus Status,
    [property: Description("Avisos de la pasarela de esta licencia desde que se abrió el pago (la cola de eventos), del más reciente al primero.")]
    IReadOnlyList<PaymentEventDto>? Events = null,
    [property: Description("Ampliaciones de espacio que pasan a la suscripción nueva: las ya pagadas si se vuelve a contratar con el periodo en marcha.")]
    int StoragePacks = 0,
    [property: Description("Equipos que se pagan con la licencia de club: los vinculados al club (0 en la individual).")]
    int Teams = 0);
