using Atilen.Application.Licensing;
using Atilen.Domain.Clubs;
using Atilen.Domain.Licensing;

namespace Atilen.Application.Tests;

// Lo que paga aparte la licencia de un club (técnicos, equipos de más del que lleva y ampliaciones de espacio): con un
// periodo pagado, lo añadido se cobra al momento, la parte que queda hasta la renovación; en la prueba entra en el primer
// cobro, y lo quitado deja de pagarse en la renovación.
public class ClubLicenseBillingTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Linked = DateOnly.FromDateTime(Start.UtcDateTime);

    [Fact]
    public async Task The_first_team_goes_with_the_club_license_and_only_the_others_are_paid_apart()
    {
        var world = new World(Linked.AddDays(5));
        Assert.Equal((1, 0, 0), (world.Club.Teams.Count, world.Club.BilledTeams, world.License.Teams));

        world.Club.AddTeam(Guid.NewGuid(), Start);
        world.Club.AddTeam(Guid.NewGuid(), Start);
        await world.Billing().SyncClubTeamsAsync(world.Club, world.License, default);

        Assert.Equal((3, 2), (world.Club.Teams.Count, world.License.Teams));
        Assert.Equal(2, world.Changes.Single().Quantity);
    }

    [Fact]
    public async Task In_the_trial_a_new_team_counts_at_once_and_is_charged_with_the_first_payment()
    {
        var world = new World(Linked.AddDays(5));
        world.Club.AddTeam(Guid.NewGuid(), Start);

        var charged = await world.Billing().SyncClubTeamsAsync(world.Club, world.License, default);

        Assert.Equal((0, 1), (charged, world.License.Teams));
        // La suscripción ya lleva el equipo de más para el primer cobro, sin cobrar nada ahora.
        Assert.Equal(new AddOnChange(world.License.Id, "sub_1", LicenseItem.Team, 1, 0, world.License.ValidUntil), Assert.Single(world.Changes));
    }

    [Fact]
    public async Task With_a_paid_period_a_new_team_is_charged_now_for_the_days_left()
    {
        var world = new World(Linked.AddDays(5)).Paid();
        var today = world.PeriodEnd.AddDays(-14);
        world.Today = today;
        world.Club.AddTeam(Guid.NewGuid(), Start);

        var charged = await world.Billing().SyncClubTeamsAsync(world.Club, world.License, default);

        var periodDays = world.PeriodEnd.DayNumber - world.PeriodEnd.AddMonths(-1).DayNumber;
        var expected = (int)Math.Round(200m * 15 / periodDays, MidpointRounding.AwayFromZero);
        Assert.Equal(expected, charged);
        Assert.Equal((LicenseItem.Team, 1, expected), (world.Changes[0].Item, world.Changes[0].Quantity, world.Changes[0].ChargeNowCents));
    }

    [Fact]
    public async Task Adding_coaches_in_a_paid_period_charges_each_one_for_the_rest_of_the_period()
    {
        var world = new World(Linked.AddDays(5)).Paid();
        world.Today = world.PeriodEnd.AddDays(-9);

        var charged = await world.Billing().ChangeAsync(world.License, LicenseItem.StaffSeat, 2, default);

        var periodDays = world.PeriodEnd.DayNumber - world.PeriodEnd.AddMonths(-1).DayNumber;
        Assert.Equal((int)Math.Round(2 * 250m * 10 / periodDays, MidpointRounding.AwayFromZero), charged);
        Assert.Equal((2, 2), (world.License.StaffSeats, world.Changes.Single().Quantity));
    }

    [Fact]
    public async Task Removing_a_team_charges_nothing_and_takes_it_and_its_storage_out_of_the_renewal()
    {
        var world = new World(Linked.AddDays(5));
        var filial = Guid.NewGuid();
        world.Club.AddTeam(filial, Start);
        await world.Billing().SyncClubTeamsAsync(world.Club, world.License, default);
        world.Club.SetTeamStoragePacks(filial, 2);
        await world.Billing().ChangeAsync(world.License, LicenseItem.StoragePack, world.Club.StoragePacks, default);
        world.Paid();
        world.Today = world.PeriodEnd.AddDays(-10);
        world.Changes.Clear();

        world.Club.RemoveTeam(filial);
        var charged = await world.Billing().SyncClubTeamsAsync(world.Club, world.License, default);

        Assert.Equal(0, charged);
        Assert.Equal(LicenseAddOns.None, world.License.RenewalAddOns);
        // Lo pagado sigue hasta la renovación.
        Assert.Equal((1, 2), (world.License.Teams, world.License.StoragePacks));
        Assert.Equal([(LicenseItem.Team, 0, 0), (LicenseItem.StoragePack, 0, 0)], world.Changes.Select(c => (c.Item, c.Quantity, c.ChargeNowCents)).ToList());
    }

    [Fact]
    public async Task Before_contracting_teams_are_only_noted_and_nothing_reaches_the_payment_provider()
    {
        var world = new World(Linked.AddDays(5), contracted: false);
        world.Club.AddTeam(Guid.NewGuid(), Start);

        var charged = await world.Billing().SyncClubTeamsAsync(world.Club, world.License, default);

        Assert.Equal((0, 1), (charged, world.License.Teams));
        Assert.Empty(world.Changes);
    }

    private sealed class World
    {
        public Club Club { get; }
        public AccountLicense License { get; }
        public List<AddOnChange> Changes { get; } = [];
        public DateOnly Today { get; set; }
        public DateOnly PeriodEnd { get; private set; }

        public World(DateOnly today, bool contracted = true)
        {
            Today = today;
            Club = Club.Register(Guid.NewGuid(), "CD Vallobín", Start);
            Club.AddTeam(Guid.NewGuid(), Start);
            License = AccountLicense.StartForClub(Club.Id, Linked, 30, Start);
            License.ChangeTeams(Club.BilledTeams, Linked, Start);
            if (contracted) License.Subscribe(BillingInterval.Monthly, new LicenseAddOns(0, Club.BilledTeams, 0), "mock", "sub_1", "cus_1", Start);
        }

        // Primer mes ya cobrado: el periodo pagado acaba un mes después del fin de la prueba.
        public World Paid()
        {
            PeriodEnd = License.TrialEndsOn.AddMonths(1);
            License.RecordPaidPeriod(PeriodEnd, Start);
            return this;
        }

        public ClubLicenseBilling Billing() => new(new RecordingGateway(Changes), new Catalog(), new FixedClock(Today));
    }

    private sealed class RecordingGateway(List<AddOnChange> changes) : ILicensePaymentGateway
    {
        public string Provider => "mock";
        public bool RenewsByWebhook => false;
        public Task<CheckoutSession> BeginCheckoutAsync(CheckoutRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<CheckoutResult> GetCheckoutAsync(string sessionId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task CancelRenewalAsync(string subscriptionRef, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task ResumeRenewalAsync(string subscriptionRef, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task ChangeRenewalAsync(string subscriptionRef, LicenseItem item, BillingInterval interval, LicenseAddOns addOns, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public ReceivedWebhook ReadWebhook(string payload, string? signature) => throw new NotSupportedException();

        public Task ChangeAddOnAsync(AddOnChange change, CancellationToken cancellationToken)
        {
            changes.Add(change);
            return Task.CompletedTask;
        }
    }

    private sealed class Catalog : ILicensingCatalog
    {
        public Task<LicensingSettings> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult(LicensingSettings.CreateDefault(Start));
        public void Invalidate() { }
    }

    private sealed class FixedClock(DateOnly today) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(today.ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero);
    }
}
