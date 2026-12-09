using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Licensing;

namespace Atilen.Domain.Tests;

public class AccountLicenseTests
{
    private static readonly DateOnly Linked = TestData.Today;

    private static AccountLicense NewLicense() => AccountLicense.StartForClub(Guid.NewGuid(), Linked, 30, TestData.Now);

    [Fact]
    public void The_trial_admits_its_coaches_until_the_club_license_is_contracted()
    {
        var license = NewLicense();

        Assert.Equal(LicenseStatus.Trial, license.StatusOn(Linked.AddDays(30)));
        Assert.Equal(LicenseStatus.Expired, license.StatusOn(Linked.AddDays(31)));
        Assert.False(license.IsContracted);
        Assert.Equal(2, license.StaffLimit(trialStaffSeats: 2));
        Assert.Null(license.RenewsOn);
    }

    [Fact]
    public void Contracting_during_the_trial_charges_nothing_until_it_ends_and_keeps_the_chosen_coaches()
    {
        var license = NewLicense();

        license.Subscribe(BillingInterval.Monthly, LicenseAddOns.None, "mock", "mocksub_1", null, TestData.Now);

        Assert.Null(license.PaidUntil);
        Assert.True(license.IsContracted);
        Assert.Equal(0, license.StaffLimit(trialStaffSeats: 2));
        Assert.Equal(Linked.AddDays(31), license.RenewsOn);
        Assert.Equal(LicenseStatus.Trial, license.StatusOn(Linked.AddDays(30)));
    }

    [Fact]
    public void A_renewing_subscription_keeps_access_for_a_few_days_while_it_is_charged()
    {
        var license = NewLicense();
        license.Subscribe(BillingInterval.Monthly, new LicenseAddOns(1, 0, 0), "mock", null, null, TestData.Now);
        var trialEnd = license.TrialEndsOn;

        Assert.Equal(LicenseStatus.Active, license.StatusOn(trialEnd.AddDays(AccountLicense.RenewalGraceDays)));
        Assert.Equal(LicenseStatus.Expired, license.StatusOn(trialEnd.AddDays(AccountLicense.RenewalGraceDays + 1)));

        license.CancelRenewal(TestData.Now);
        Assert.Equal(LicenseStatus.Expired, license.StatusOn(trialEnd.AddDays(1)));
    }

    [Fact]
    public void Renewals_follow_on_without_gaps_and_apply_the_requested_changes()
    {
        var license = NewLicense();
        license.Subscribe(BillingInterval.Monthly, new LicenseAddOns(3, 0, 0), "mock", null, null, TestData.Now);
        var trialEnd = license.TrialEndsOn;

        license.RecordRenewal(license.RenewalPeriodEnd(BillingInterval.Monthly, trialEnd.AddDays(1)), TestData.Now);
        Assert.Equal(trialEnd.AddMonths(1), license.PaidUntil);

        var today = trialEnd.AddDays(5);
        license.ChangeRenewal(BillingInterval.Yearly, today, TestData.Now);
        license.ChangeStaffSeats(1, today, TestData.Now);
        Assert.Equal((BillingInterval.Monthly, 3), (license.Interval, license.StaffSeats));
        Assert.Equal((BillingInterval.Yearly, 1), (license.NextInterval, license.NextStaffSeats));
        // Con la reducción pedida, los nombramientos ya no pueden pasar de lo que se pagará en la renovación.
        Assert.Equal(1, license.StaffLimit(trialStaffSeats: 2));

        license.RecordRenewal(license.RenewalPeriodEnd(BillingInterval.Yearly, license.ValidUntil.AddDays(1)), TestData.Now);
        Assert.Equal((BillingInterval.Yearly, 1), (license.Interval, license.StaffSeats));
        Assert.Null(license.NextInterval);
        Assert.Null(license.NextStaffSeats);
        Assert.Equal(trialEnd.AddMonths(1).AddMonths(12), license.PaidUntil);
    }

    [Fact]
    public void Changes_during_the_trial_apply_at_once()
    {
        var license = NewLicense();
        license.Subscribe(BillingInterval.Monthly, new LicenseAddOns(4, 0, 0), "mock", null, null, TestData.Now);

        license.ChangeRenewal(BillingInterval.Yearly, Linked.AddDays(3), TestData.Now);
        var added = license.ChangeStaffSeats(2, Linked.AddDays(3), TestData.Now);

        Assert.Equal(0, added);
        Assert.Equal((BillingInterval.Yearly, 2), (license.Interval, license.StaffSeats));
        Assert.Null(license.NextInterval);
        Assert.Null(license.NextStaffSeats);
        // Durante la prueba no hay nada pagado: añadir técnicos no cobra nada hasta el primer cobro.
        Assert.Equal(0, license.ProrationCents(license.ChangeStaffSeats(5, Linked.AddDays(3), TestData.Now), 2500, Linked.AddDays(3)));
        Assert.Equal(5, license.StaffSeats);
    }

    [Fact]
    public void Adding_coaches_in_a_paid_period_applies_at_once_and_charges_the_rest_of_the_period()
    {
        var license = NewLicense();
        license.Subscribe(BillingInterval.Monthly, new LicenseAddOns(1, 0, 0), "mock", null, null, TestData.Now);
        var periodEnd = Linked.AddDays(30).AddMonths(1);
        license.RecordPaidPeriod(periodEnd, TestData.Now);
        var periodDays = periodEnd.DayNumber - periodEnd.AddMonths(-1).DayNumber;
        var today = periodEnd.AddDays(-9);

        var added = license.ChangeStaffSeats(3, today, TestData.Now);

        Assert.Equal(2, added);
        Assert.Equal(3, license.StaffSeats);
        Assert.Equal(3, license.StaffLimit(trialStaffSeats: 2));
        // Dos técnicos a 2,50 € durante los 10 días que quedan (hoy incluido).
        Assert.Equal((int)Math.Round(2 * 250m * 10 / periodDays, MidpointRounding.AwayFromZero), license.ProrationCents(added, 250, today));
    }

    [Fact]
    public void Each_team_has_what_every_team_includes_plus_its_packs_once_contracted()
    {
        var license = NewLicense();

        // En la prueba sin contratar, cada equipo tiene solo lo que incluye.
        Assert.Equal(StorageUnits.Gb(50), license.TeamStorageLimitBytes(50, 50, 2));
        Assert.Equal(ErrorCode.LicenseStorageContractRequired, Assert.Throws<DomainException>(() => license.ChangeStoragePacks(1, Linked, TestData.Now)).Code);

        // Contratada durante la prueba: vale ya y no se cobra nada hasta el primer cobro.
        license.Subscribe(BillingInterval.Monthly, LicenseAddOns.None, "mock", null, null, TestData.Now);
        var added = license.ChangeStoragePacks(2, Linked.AddDays(3), TestData.Now);
        Assert.Equal((2, StorageUnits.Gb(150)), (added, license.TeamStorageLimitBytes(50, 50, 2)));
        // El del club: lo de cada equipo más las ampliaciones de todos.
        Assert.Equal(StorageUnits.Gb(3 * 50 + 2 * 50), license.ClubStorageLimitBytes(50, 50, teams: 3));
        Assert.Equal(0, license.ProrationCents(added, 150, Linked.AddDays(3)));
    }

    [Fact]
    public void Adding_storage_in_a_paid_period_charges_the_rest_and_removing_it_waits_for_the_renewal()
    {
        var license = NewLicense();
        license.Subscribe(BillingInterval.Monthly, LicenseAddOns.None, "mock", null, null, TestData.Now);
        var periodEnd = Linked.AddDays(30).AddMonths(1);
        license.RecordPaidPeriod(periodEnd, TestData.Now);
        var periodDays = periodEnd.DayNumber - periodEnd.AddMonths(-1).DayNumber;
        var today = periodEnd.AddDays(-9);

        var added = license.ChangeStoragePacks(3, today, TestData.Now);
        Assert.Equal((int)Math.Round(3 * 150m * 10 / periodDays, MidpointRounding.AwayFromZero), license.ProrationCents(added, 150, today));

        Assert.Equal(0, license.ChangeStoragePacks(1, today, TestData.Now));
        // Lo pagado sigue contratado hasta la renovación, que ya paga solo lo que queda.
        Assert.Equal((3, 1, 1), (license.StoragePacks, license.NextStoragePacks, license.RenewalStoragePacks));

        license.RecordRenewal(periodEnd.AddMonths(1), TestData.Now);
        Assert.Equal((1, (int?)null), (license.StoragePacks, license.NextStoragePacks));
    }

    [Fact]
    public void Paid_storage_carries_over_to_a_new_subscription_while_the_period_lasts()
    {
        var license = NewLicense();
        Assert.Equal(0, license.StoragePacksToCarry(Linked));

        license.Subscribe(BillingInterval.Monthly, LicenseAddOns.None, "mock", null, null, TestData.Now);
        license.ChangeStoragePacks(2, Linked, TestData.Now);
        license.CancelRenewal(TestData.Now);
        Assert.Equal(2, license.StoragePacksToCarry(Linked));

        license.Subscribe(BillingInterval.Yearly, new LicenseAddOns(0, 0, license.StoragePacksToCarry(Linked)), "mock", null, null, TestData.Now);
        Assert.Equal(2, license.StoragePacks);
        Assert.Equal(0, license.StoragePacksToCarry(license.ValidUntil.AddDays(30)));
    }

    [Fact]
    public void An_individual_license_has_no_video_space()
    {
        var license = AccountLicense.StartForCoach(Guid.NewGuid(), Linked, 30, TestData.Now);

        Assert.Equal(0, license.TeamStorageLimitBytes(50, 50, 3));
        Assert.Equal(ErrorCode.LicenseStorageClubOnly, Assert.Throws<DomainException>(() => license.ChangeStoragePacks(1, Linked, TestData.Now)).Code);
    }

    [Theory]
    [InlineData(2_500_000_000, "2,5 GB")]
    [InlineData(50_000_000_000, "50 GB")]
    [InlineData(123_400_000_000, "123 GB")]
    [InlineData(349_500_000, "350 MB")]
    [InlineData(0, "0 MB")]
    public void Sizes_read_like_cloudflare_bills_them(long bytes, string expected) => Assert.Equal(expected, StorageUnits.Text(bytes));

    [Fact]
    public void Coaches_are_only_bought_with_the_club_license_contracted_and_renewing()
    {
        var license = NewLicense();

        Assert.Equal(ErrorCode.LicenseClubRequired, Assert.Throws<DomainException>(() => license.ChangeStaffSeats(2, Linked, TestData.Now)).Code);

        license.Subscribe(BillingInterval.Monthly, LicenseAddOns.None, "mock", null, null, TestData.Now);
        license.CancelRenewal(TestData.Now);
        Assert.Equal(ErrorCode.LicenseNoSubscription, Assert.Throws<DomainException>(() => license.ChangeStaffSeats(2, Linked, TestData.Now)).Code);
    }

    [Fact]
    public void Repeated_payment_notices_never_shorten_the_paid_period()
    {
        var license = NewLicense();
        license.RecordPaidPeriod(Linked.AddDays(90), TestData.Now);
        license.RecordPaidPeriod(Linked.AddDays(60), TestData.Now);

        Assert.Equal(Linked.AddDays(90), license.PaidUntil);
    }

    [Fact]
    public void Without_a_subscription_there_is_nothing_to_cancel_or_change()
    {
        var license = NewLicense();

        Assert.Throws<DomainException>(() => license.CancelRenewal(TestData.Now));
        Assert.Throws<DomainException>(() => license.ChangeRenewal(BillingInterval.Monthly, Linked, TestData.Now));
        Assert.Throws<DomainException>(() => license.ResumeRenewal(Linked, TestData.Now));
    }

    [Fact]
    public void Payments_record_the_period_price_the_coaches_and_the_months_of_the_interval()
    {
        var license = NewLicense();
        var payment = LicensePayment.Begin(license, LicensePaymentKind.Subscription, BillingInterval.Yearly, new LicenseAddOns(6, 0, 0), 0, 19900, "EUR", "mock", "mock_1", TestData.Now);

        Assert.Equal((12, 6), (payment.Months, payment.StaffSeats));
        Assert.Equal(0, payment.AmountCents);
        Assert.Equal(19900, payment.PeriodPriceCents);
        payment.MarkPaid(TestData.Now);
        Assert.Throws<DomainException>(() => payment.MarkPaid(TestData.Now));
    }

    [Fact]
    public void An_individual_license_belongs_to_one_player_or_coach_and_bills_its_own_price()
    {
        var playerId = Guid.NewGuid();
        var coachId = Guid.NewGuid();

        var player = AccountLicense.StartForPlayer(playerId, Linked, 30, TestData.Now);
        var coach = AccountLicense.StartForCoach(coachId, Linked, 30, TestData.Now);

        Assert.Equal((LicenseHolder.Player, playerId, (Guid?)null, (Guid?)null), (player.Holder, player.HolderId, player.ClubId, player.CoachId));
        Assert.Equal((LicenseHolder.Coach, coachId, (Guid?)null, (Guid?)null), (coach.Holder, coach.HolderId, coach.ClubId, coach.PlayerId));
        Assert.Equal((LicenseItem.IndividualPlayer, LicenseItem.IndividualCoach), (player.Item, coach.Item));
        Assert.True(player.IsIndividual && coach.IsIndividual);
        Assert.False(NewLicense().IsIndividual);
        Assert.Equal(LicenseItem.Club, NewLicense().Item);
        Assert.Equal(LicenseStatus.Trial, coach.StatusOn(Linked.AddDays(30)));
        Assert.Equal(LicenseStatus.Expired, coach.StatusOn(Linked.AddDays(31)));
    }

    [Fact]
    public void An_individual_license_never_carries_coaches()
    {
        var license = AccountLicense.StartForCoach(Guid.NewGuid(), Linked, 30, TestData.Now);

        Assert.Equal(0, license.StaffLimit(trialStaffSeats: 2));
        Assert.Equal(ErrorCode.LicenseStaffSeatsClubOnly,
            Assert.Throws<DomainException>(() => license.Subscribe(BillingInterval.Monthly, new LicenseAddOns(1, 0, 0), "mock", null, null, TestData.Now)).Code);
        Assert.Equal(ErrorCode.LicenseStaffSeatsClubOnly,
            Assert.Throws<DomainException>(() => LicensePayment.Begin(license, LicensePaymentKind.Subscription, BillingInterval.Monthly, new LicenseAddOns(2, 0, 0), 0, 990, "EUR", "mock", "mock_2", TestData.Now)).Code);

        license.Subscribe(BillingInterval.Yearly, LicenseAddOns.None, "mock", null, null, TestData.Now);
        Assert.Equal(ErrorCode.LicenseStaffSeatsClubOnly, Assert.Throws<DomainException>(() => license.ChangeStaffSeats(1, Linked, TestData.Now)).Code);
        Assert.Equal(0, license.StaffLimit(trialStaffSeats: 2));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 0)]
    [InlineData(4, 3)]
    public void The_club_license_carries_one_team_and_each_other_is_paid_apart(int clubTeams, int billed) =>
        Assert.Equal(billed, AccountLicense.BilledTeamsOf(clubTeams));

    [Fact]
    public void Teams_are_only_noted_before_contracting_and_enter_the_first_charge()
    {
        var license = NewLicense();

        Assert.Equal(0, license.ChangeTeams(3, Linked, TestData.Now));
        Assert.Equal((3, (int?)null), (license.Teams, license.NextTeams));

        license.Subscribe(BillingInterval.Monthly, new LicenseAddOns(0, 3, 0), "mock", null, null, TestData.Now);
        // Contratada en la prueba: el equipo nuevo vale ya y no se cobra nada hasta el primer cobro.
        var added = license.ChangeTeams(4, Linked.AddDays(3), TestData.Now);
        Assert.Equal((1, 4, 0), (added, license.Teams, license.ProrationCents(added, 200, Linked.AddDays(3))));
    }

    [Fact]
    public void Adding_a_team_in_a_paid_period_charges_the_rest_and_removing_it_waits_for_the_renewal()
    {
        var license = NewLicense();
        license.Subscribe(BillingInterval.Monthly, new LicenseAddOns(0, 2, 0), "mock", null, null, TestData.Now);
        var periodEnd = Linked.AddDays(30).AddMonths(1);
        license.RecordPaidPeriod(periodEnd, TestData.Now);
        var periodDays = periodEnd.DayNumber - periodEnd.AddMonths(-1).DayNumber;
        var today = periodEnd.AddDays(-14);

        var added = license.ChangeTeams(3, today, TestData.Now);
        // Un equipo a 2 € durante los 15 días que quedan (hoy incluido).
        Assert.Equal((int)Math.Round(200m * 15 / periodDays, MidpointRounding.AwayFromZero), license.ProrationCents(added, 200, today));

        Assert.Equal(0, license.ChangeTeams(2, today, TestData.Now));
        Assert.Equal((3, (int?)2, 2), (license.Teams, license.NextTeams, license.RenewalTeams));
        Assert.Equal(new LicenseAddOns(0, 2, 0), license.RenewalAddOns);

        license.RecordRenewal(periodEnd.AddMonths(1), TestData.Now);
        Assert.Equal((2, (int?)null), (license.Teams, license.NextTeams));
    }

    [Fact]
    public void With_the_renewal_cancelled_no_team_is_added_that_nobody_will_pay()
    {
        var license = NewLicense();
        license.Subscribe(BillingInterval.Monthly, new LicenseAddOns(0, 2, 0), "mock", null, null, TestData.Now);
        license.CancelRenewal(TestData.Now);

        Assert.Equal(ErrorCode.LicenseTeamsRenewalRequired, Assert.Throws<DomainException>(() => license.ChangeTeams(3, Linked, TestData.Now)).Code);
        // Quitar sí se puede: en la prueba vale ya; con un periodo pagado quedaría para la renovación.
        Assert.Equal(0, license.ChangeTeams(1, Linked, TestData.Now));
        Assert.Equal(1, license.Teams);

        var coach = AccountLicense.StartForCoach(Guid.NewGuid(), Linked, 30, TestData.Now);
        Assert.Equal(ErrorCode.LicenseTeamsClubOnly, Assert.Throws<DomainException>(() => coach.ChangeTeams(1, Linked, TestData.Now)).Code);
        Assert.Equal(ErrorCode.LicenseTeamsClubOnly,
            Assert.Throws<DomainException>(() => coach.Subscribe(BillingInterval.Monthly, new LicenseAddOns(0, 1, 0), "mock", null, null, TestData.Now)).Code);
    }

    [Fact]
    public void The_club_price_adds_each_coach_each_team_and_each_storage_pack()
    {
        var settings = LicensingSettings.CreateDefault(TestData.Now);

        // 9,90 € + 2 técnicos a 2,50 € + 3 equipos a 2 € + 1 ampliación a 1,50 €.
        Assert.Equal(990 + 2 * 250 + 3 * 200 + 150, settings.SubscriptionPriceCents(LicenseItem.Club, BillingInterval.Monthly, new LicenseAddOns(2, 3, 1)));
        Assert.Equal(9900 + 3 * 2000, settings.SubscriptionPriceCents(LicenseItem.Club, BillingInterval.Yearly, new LicenseAddOns(0, 3, 0)));
    }

    [Fact]
    public void The_catalog_prices_the_individual_licenses_without_coaches()
    {
        var settings = LicensingSettings.CreateDefault(TestData.Now);

        Assert.Equal(490, settings.SubscriptionPriceCents(LicenseItem.IndividualPlayer, BillingInterval.Monthly, LicenseAddOns.None));
        Assert.Equal(9900, settings.SubscriptionPriceCents(LicenseItem.IndividualCoach, BillingInterval.Yearly, LicenseAddOns.None));
        Assert.Equal(
            settings.PriceCents(LicenseItem.Club, BillingInterval.Monthly) + 2 * settings.PriceCents(LicenseItem.StaffSeat, BillingInterval.Monthly),
            settings.SubscriptionPriceCents(LicenseItem.Club, BillingInterval.Monthly, new LicenseAddOns(2, 0, 0)));
    }
}
