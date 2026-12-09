using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;

namespace Atilen.Domain.Licensing;

// Licencia de uso de una cuenta. La de club es una por club, cubre los equipos que tiene vinculados (el primer equipo y sus
// filiales) y da todas las funciones al club, que hace lo mismo que su cuerpo técnico. Aparte de la licencia se paga cada
// equipo, que trae su propio espacio de vídeo (unos GB incluidos, también en la prueba, que el club amplía por bloques para
// ese equipo una vez contratada la licencia), y los técnicos con cuenta: una bolsa de licencias de técnico del club, que
// las reparte entre sus equipos como quiera. Lo que se añade con un periodo pagado se cobra al momento, la parte que queda
// hasta la renovación; lo que se quita deja de pagarse en la renovación. Sin licencia de club vigente, el club, el cuerpo
// técnico y los jugadores de sus equipos pierden el acceso a los datos privados (que se conservan), no a los datos públicos.
// La individual es la de un jugador o un entrenador para sus herramientas propias (su biblioteca, su planificación, su
// seguimiento y, el entrenador, la previa de los partidos) cuando no le cubre la de un club; nunca abre los datos privados
// de ningún equipo. Las dos empiezan con un periodo de prueba (una sola vez por cuenta) y después se pagan como
// suscripción mensual o anual que se renueva sola hasta que se cancela.
public sealed class AccountLicense : AggregateRoot
{
    // Días de cortesía tras el fin de lo pagado mientras se cobra la renovación (la pasarela reintenta los cobros
    // fallidos durante unos días antes de dar la suscripción por perdida).
    public const int RenewalGraceDays = 3;

    public LicenseHolder Holder { get; private set; }

    // Solo uno de los tres, el del dueño.
    public Guid? ClubId { get; private set; }
    public Guid? PlayerId { get; private set; }
    public Guid? CoachId { get; private set; }

    public DateOnly TrialEndsOn { get; private set; }
    public DateOnly? PaidUntil { get; private set; }

    // Suscripción contratada: null mientras no se ha contratado la licencia.
    public BillingInterval? Interval { get; private set; }
    public bool AutoRenew { get; private set; }

    // Licencias de técnico contratadas: la bolsa del club para todos sus equipos (0 en la individual).
    public int StaffSeats { get; private set; }

    // La licencia de club lleva un equipo (09-12-2026); cada uno de más se paga aparte.
    public const int IncludedTeams = 1;

    public static int BilledTeamsOf(int clubTeams) => Math.Max(0, clubTeams - IncludedTeams);

    // Equipos que se pagan aparte en el periodo en curso: los del club menos el que lleva la licencia (0 en la individual).
    public int Teams { get; private set; }

    // Ampliaciones del espacio de vídeo que se pagan en el periodo en curso: la suma de las de todos los equipos del club
    // (bloques de LicensingSettings.StoragePackGb; cada equipo tiene las suyas en ClubTeam.StoragePacks; 0 en la individual).
    public int StoragePacks { get; private set; }

    // Cambios pedidos para la próxima renovación: facturación y reducción de técnicos, de equipos o de espacio.
    public BillingInterval? NextInterval { get; private set; }
    public int? NextStaffSeats { get; private set; }
    public int? NextTeams { get; private set; }
    public int? NextStoragePacks { get; private set; }

    // Referencias en la pasarela (cliente y suscripción de Stripe, o las simuladas).
    public string? Provider { get; private set; }
    public string? CustomerRef { get; private set; }
    public string? SubscriptionRef { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    private AccountLicense() { }

    public static AccountLicense StartForClub(Guid clubId, DateOnly startedOn, int trialDays, DateTimeOffset now) =>
        Start(LicenseHolder.Club, clubId, startedOn, trialDays, now);

    public static AccountLicense StartForPlayer(Guid playerId, DateOnly startedOn, int trialDays, DateTimeOffset now) =>
        Start(LicenseHolder.Player, playerId, startedOn, trialDays, now);

    public static AccountLicense StartForCoach(Guid coachId, DateOnly startedOn, int trialDays, DateTimeOffset now) =>
        Start(LicenseHolder.Coach, coachId, startedOn, trialDays, now);

    private static AccountLicense Start(LicenseHolder holder, Guid holderId, DateOnly startedOn, int trialDays, DateTimeOffset now)
    {
        Guard.InRange(trialDays, 0, 365, "días de prueba");
        Guard.NotEmpty(holderId, nameof(holderId));
        return new AccountLicense
        {
            Id = NewId(),
            Holder = holder,
            ClubId = holder == LicenseHolder.Club ? holderId : null,
            PlayerId = holder == LicenseHolder.Player ? holderId : null,
            CoachId = holder == LicenseHolder.Coach ? holderId : null,
            TrialEndsOn = startedOn.AddDays(trialDays),
            CreatedAt = now,
            UpdatedAt = now,
        };
    }

    public Guid HolderId => ClubId ?? PlayerId ?? CoachId ?? Guid.Empty;

    public bool IsIndividual => Holder != LicenseHolder.Club;

    // Concepto principal de la suscripción (los técnicos van aparte, solo en la de club).
    public LicenseItem Item => Holder switch
    {
        LicenseHolder.Player => LicenseItem.IndividualPlayer,
        LicenseHolder.Coach => LicenseItem.IndividualCoach,
        _ => LicenseItem.Club,
    };

    public LicenseStatus StatusOn(DateOnly today) =>
        PaidUntil is { } paid && paid >= today ? LicenseStatus.Active
        : TrialEndsOn >= today ? LicenseStatus.Trial
        : IsRenewing && ValidUntil.AddDays(RenewalGraceDays) >= today ? LicenseStatus.Active
        : LicenseStatus.Expired;

    public bool IsActiveOn(DateOnly today) => StatusOn(today) != LicenseStatus.Expired;

    public DateOnly ValidUntil => PaidUntil is { } paid && paid > TrialEndsOn ? paid : TrialEndsOn;

    public bool IsContracted => Interval is not null;

    public bool IsRenewing => AutoRenew && Interval is not null;

    // Día del próximo cobro de la suscripción: el siguiente al último con acceso.
    public DateOnly? RenewsOn => IsRenewing ? ValidUntil.AddDays(1) : null;

    // Técnicos, equipos y ampliaciones de espacio que entran en la próxima renovación.
    public int RenewalStaffSeats => NextStaffSeats ?? StaffSeats;
    public int RenewalTeams => NextTeams ?? Teams;
    public int RenewalStoragePacks => NextStoragePacks ?? StoragePacks;

    // Lo que se paga aparte de la licencia en el periodo en curso y lo que entra en la próxima renovación.
    public LicenseAddOns AddOns => new(StaffSeats, Teams, StoragePacks);
    public LicenseAddOns RenewalAddOns => new(RenewalStaffSeats, RenewalTeams, RenewalStoragePacks);

    // Técnicos que admite ahora la licencia: los de la prueba mientras no se ha contratado; después, los contratados o,
    // si hay una reducción pedida, los de la renovación, para no llegar a ella con más técnicos de los que se pagan. La
    // individual no tiene técnicos.
    public int StaffLimit(int trialStaffSeats) =>
        IsIndividual ? 0
        : !IsContracted ? trialStaffSeats
        : NextStaffSeats is { } next && next < StaffSeats ? next : StaffSeats;

    // Espacio de vídeo de un equipo del club: lo que incluye cada equipo más sus ampliaciones, que solo valen con la licencia
    // contratada (en la prueba, lo incluido). La individual no sube vídeos.
    public long TeamStorageLimitBytes(int includedGb, int packGb, int teamStoragePacks) =>
        IsIndividual ? 0 : (includedGb + (IsContracted ? (long)teamStoragePacks : 0) * packGb) * StorageUnits.BytesPerGb;

    // Espacio de todos los equipos del club: lo que incluye cada uno más las ampliaciones que valen ahora (las de la
    // renovación, que son la suma de las de sus equipos).
    public long ClubStorageLimitBytes(int includedGb, int packGb, int teams) =>
        IsIndividual ? 0 : ((long)teams * includedGb + (IsContracted ? (long)RenewalStoragePacks : 0) * packGb) * StorageUnits.BytesPerGb;

    // Ampliaciones que pasan a una suscripción nueva: las ya pagadas si el periodo sigue en marcha; en la prueba, ninguna.
    public int StoragePacksToCarry(DateOnly today) => !IsIndividual && IsContracted && IsActiveOn(today) ? StoragePacks : 0;

    // Hasta dónde llega un periodo nuevo que empieza al acabar lo que ya hay (o hoy, si ha caducado): pagar durante
    // la prueba o antes de que acabe el mes no quita días.
    public DateOnly NextPeriodEnd(BillingInterval interval, DateOnly today)
    {
        var from = ValidUntil > today ? ValidUntil : today;
        return from.AddMonths(interval.Months());
    }

    // Final del periodo que cobra una renovación: sigue al anterior sin huecos, salvo que lleve caducada más de los
    // días de cortesía (entonces empieza hoy).
    public DateOnly RenewalPeriodEnd(BillingInterval interval, DateOnly today)
    {
        var from = ValidUntil.AddDays(RenewalGraceDays) >= today ? ValidUntil : today;
        return from.AddMonths(interval.Months());
    }

    // Se ha completado el alta de la suscripción (la licencia y, en la de club, los técnicos que eligió, sus equipos y las
    // ampliaciones de espacio que ya tenía pagadas, si vuelve a contratar con el periodo aún en marcha). Lo pagado se
    // extiende cuando la pasarela confirma el cobro (RecordPaidPeriod); si se contrata durante la prueba no se cobra nada
    // hasta que acaba.
    public void Subscribe(
        BillingInterval interval, LicenseAddOns addOns, string provider, string? subscriptionRef, string? customerRef, DateTimeOffset now)
    {
        if (!Enum.IsDefined(interval)) throw new DomainException(ErrorCode.LicensePlanInvalid);
        EnsureAddOnsFit(addOns);

        Interval = interval;
        StaffSeats = Guard.NotNegative(addOns.StaffSeats, "técnicos");
        Teams = Guard.NotNegative(addOns.Teams, "equipos");
        StoragePacks = Guard.NotNegative(addOns.StoragePacks, "ampliaciones de espacio");
        AutoRenew = true;
        ClearPendingChanges();
        Provider = Guard.NotEmpty(provider, "pasarela", 40);
        SubscriptionRef = subscriptionRef ?? SubscriptionRef;
        CustomerRef = customerRef ?? CustomerRef;
        UpdatedAt = now;
    }

    // Cobro confirmado de un periodo: extiende lo pagado hasta su final (nunca lo acorta, así que los avisos
    // repetidos de la pasarela no cambian nada).
    public void RecordPaidPeriod(DateOnly periodEnd, DateTimeOffset now)
    {
        if (PaidUntil is null || periodEnd > PaidUntil) PaidUntil = periodEnd;
        UpdatedAt = now;
    }

    // Cobro de una renovación: aplica los cambios pedidos y extiende lo pagado.
    public void RecordRenewal(DateOnly periodEnd, DateTimeOffset now)
    {
        if (NextInterval is { } interval) Interval = interval;
        if (NextStaffSeats is { } seats) StaffSeats = seats;
        if (NextTeams is { } teams) Teams = teams;
        if (NextStoragePacks is { } packs) StoragePacks = packs;
        ClearPendingChanges();
        RecordPaidPeriod(periodEnd, now);
    }

    // Facturación de la próxima renovación. Si ahora mismo no hay nada cobrado (la prueba), se cambia ya.
    public void ChangeRenewal(BillingInterval interval, DateOnly today, DateTimeOffset now)
    {
        if (!IsRenewing || !IsActiveOn(today)) throw new DomainException(ErrorCode.LicenseNoSubscription);
        if (!Enum.IsDefined(interval)) throw new DomainException(ErrorCode.LicensePlanInvalid);

        if (!HasPaidPeriod(today))
        {
            Interval = interval;
            NextInterval = null;
        }
        else
        {
            NextInterval = interval == Interval ? null : interval;
        }
        UpdatedAt = now;
    }

    // Licencias de técnico, solo con la licencia de club contratada. Añadir vale ya (devuelve cuántas se añaden, para
    // cobrar su parte proporcional); quitar vale ya durante la prueba y, con un periodo pagado, desde la próxima renovación.
    public int ChangeStaffSeats(int staffSeats, DateOnly today, DateTimeOffset now)
    {
        if (IsIndividual) throw new DomainException(ErrorCode.LicenseStaffSeatsClubOnly);
        if (!IsContracted) throw new DomainException(ErrorCode.LicenseClubRequired);
        if (!IsRenewing || !IsActiveOn(today)) throw new DomainException(ErrorCode.LicenseNoSubscription);
        Guard.NotNegative(staffSeats, "técnicos");

        (StaffSeats, NextStaffSeats, var added) = Resize(StaffSeats, staffSeats, HasPaidPeriod(today));
        UpdatedAt = now;
        return added;
    }

    // Ampliaciones del espacio de vídeo que se pagan (la suma de las de todos los equipos), como los técnicos: solo con la
    // licencia de club contratada; añadir vale ya (devuelve cuántas se añaden, para cobrar su parte proporcional) y quitar,
    // con un periodo pagado, deja de pagarse en la próxima renovación (el equipo pierde el espacio al momento).
    public int ChangeStoragePacks(int storagePacks, DateOnly today, DateTimeOffset now)
    {
        if (IsIndividual) throw new DomainException(ErrorCode.LicenseStorageClubOnly);
        if (!IsContracted) throw new DomainException(ErrorCode.LicenseStorageContractRequired);
        if (!IsRenewing || !IsActiveOn(today)) throw new DomainException(ErrorCode.LicenseNoSubscription);
        Guard.NotNegative(storagePacks, "ampliaciones de espacio");

        (StoragePacks, NextStoragePacks, var added) = Resize(StoragePacks, storagePacks, HasPaidPeriod(today));
        UpdatedAt = now;
        return added;
    }

    // Equipos que se pagan aparte (BilledTeamsOf de los vinculados al club). Sin contratar (o con la licencia caducada) solo se apuntan, para el alta;
    // contratada, el que se añade vale ya (devuelve cuántos, para cobrar su parte proporcional) y el que se quita deja de
    // pagarse en la próxima renovación. Con la renovación cancelada no se añaden equipos que nadie va a pagar.
    public int ChangeTeams(int teams, DateOnly today, DateTimeOffset now)
    {
        if (IsIndividual) throw new DomainException(ErrorCode.LicenseTeamsClubOnly);
        Guard.NotNegative(teams, "equipos");

        var added = 0;
        if (!IsContracted || !IsActiveOn(today))
        {
            Teams = teams;
            NextTeams = null;
        }
        else
        {
            // Sin renovación, un equipo más no lo pagaría nadie; uno menos queda apuntado por si se reactiva.
            if (!IsRenewing && teams > Teams) throw new DomainException(ErrorCode.LicenseTeamsRenewalRequired);
            (Teams, NextTeams, added) = Resize(Teams, teams, HasPaidPeriod(today));
        }
        UpdatedAt = now;
        return added;
    }

    // Lo que se añade vale ya; lo que se quita, con un periodo pagado, queda para la renovación (sin pagado, ya).
    private static (int Current, int? Next, int Added) Resize(int current, int wanted, bool paidPeriod)
    {
        var added = Math.Max(0, wanted - current);
        return added > 0 || !paidPeriod ? (wanted, null, added) : (current, wanted == current ? null : wanted, 0);
    }

    // Parte proporcional de lo añadido (técnicos, equipos o ampliaciones de espacio) hasta el final del periodo pagado,
    // contando hoy: lo que se cobra al momento. Durante la prueba no se cobra nada: entra en el primer cobro.
    public int ProrationCents(int added, int unitPeriodPriceCents, DateOnly today)
    {
        if (added <= 0 || !HasPaidPeriod(today) || Interval is not { } interval) return 0;

        var paid = PaidUntil!.Value;
        var periodDays = paid.DayNumber - paid.AddMonths(-interval.Months()).DayNumber;
        var remaining = Math.Min(paid.DayNumber - today.DayNumber + 1, periodDays);
        return (int)Math.Round((decimal)added * unitPeriodPriceCents * remaining / periodDays, MidpointRounding.AwayFromZero);
    }

    // Deja de renovarse: el acceso sigue hasta el final de lo pagado (o de la prueba).
    public void CancelRenewal(DateTimeOffset now)
    {
        if (!IsRenewing) throw new DomainException(ErrorCode.LicenseNoSubscription);
        AutoRenew = false;
        ClearPendingChanges();
        UpdatedAt = now;
    }

    public void ResumeRenewal(DateOnly today, DateTimeOffset now)
    {
        if (!IsContracted || AutoRenew || !IsActiveOn(today)) throw new DomainException(ErrorCode.LicenseNoSubscription);
        AutoRenew = true;
        UpdatedAt = now;
    }

    // La pasarela da la suscripción por terminada (cancelada o con los cobros agotados).
    public void EndSubscription(DateTimeOffset now)
    {
        AutoRenew = false;
        ClearPendingChanges();
        UpdatedAt = now;
    }

    // La individual nunca lleva técnicos, equipos ni espacio de vídeo.
    internal void EnsureAddOnsFit(LicenseAddOns addOns)
    {
        if (!IsIndividual) return;
        if (addOns.StaffSeats != 0) throw new DomainException(ErrorCode.LicenseStaffSeatsClubOnly);
        if (addOns.Teams != 0) throw new DomainException(ErrorCode.LicenseTeamsClubOnly);
        if (addOns.StoragePacks != 0) throw new DomainException(ErrorCode.LicenseStorageClubOnly);
    }

    private void ClearPendingChanges()
    {
        NextInterval = null;
        NextStaffSeats = null;
        NextTeams = null;
        NextStoragePacks = null;
    }

    private bool HasPaidPeriod(DateOnly today) => PaidUntil is { } paid && paid >= today;
}
