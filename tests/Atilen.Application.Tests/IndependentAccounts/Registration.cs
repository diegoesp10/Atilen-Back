using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Auth;
using Atilen.Application.Auth.Register;
using Atilen.Application.Clubs.Invitations;
using Atilen.Application.Coaches.Appointments;
using Atilen.Application.Licensing;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common;
using Atilen.Domain.Competitions;
using Atilen.Domain.Licensing;
using Atilen.Domain.Players;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using Microsoft.Extensions.Options;
using static Atilen.Application.Tests.IndependentAccounts.IndependentAccountTestBase;

namespace Atilen.Application.Tests.IndependentAccounts;

internal sealed class Registration
{
    public List<Player> Players { get; } = [];
    public List<Coach> Coaches { get; } = [];
    public List<(LicenseHolder Holder, Guid Id)> Trials { get; } = [];
    public int Saves { get; private set; }

    public RegisterHandler Handler()
    {
        var identity = Fake<IIdentityService>(
            (nameof(IIdentityService.CreateUserAsync), _ => Task.FromResult(Guid.NewGuid())),
            (nameof(IIdentityService.GetSessionStampAsync), _ => Task.FromResult("sello")));
        var players = Fake<IPlayerStore>(
            (nameof(IPlayerStore.Add), args => Run(() => Players.Add((Player)args[0]!))),
            (nameof(IPlayerStore.GetByUserIdAsync), args => Task.FromResult(Players.FirstOrDefault(p => p.UserId == (Guid)args[0]!))));
        var coaches = Fake<ICoachStore>(
            (nameof(ICoachStore.Add), args => Run(() => Coaches.Add((Coach)args[0]!))),
            (nameof(ICoachStore.GetByUserIdAsync), args => Task.FromResult(Coaches.FirstOrDefault(c => c.UserId == (Guid)args[0]!))));
        // Con club se canjea un código; sin club, nada de eso: solo la prueba de su licencia.
        Func<object?[], object?> startTrial = args =>
        {
            Trials.Add(((LicenseHolder)args[0]!, (Guid)args[1]!));
            return Task.FromResult(AccountLicense.StartForCoach(Guid.NewGuid(), Today, 30, Now));
        };
        var licenses = Fake<ILicenseGate>((nameof(ILicenseGate.StartIndividualTrialAsync), startTrial));
        var appointments = Fake<ICoachAppointmentStore>();
        var squads = Fake<ISquadStore>();
        var teams = Fake<ITeamStore>();
        var stores = new AccountStores(players, coaches, Fake<IClubStore>(), appointments, squads, teams, Fake<ICompetitionStore>(), licenses,
            TimeProvider.System, Fake<Atilen.Application.Seasons.ISeasonContext>());

        return new RegisterHandler(
            identity,
            stores,
            new AppointmentRedemption(appointments, squads, teams, licenses, new RecordedAudit()),
            Fake<IClubInvitationStore>(),
            Options.Create(new RegistrationOptions()),
            Fake<IUnitOfWork>((nameof(IUnitOfWork.SaveChangesAsync), _ => Task.FromResult(++Saves))),
            Fake<ITokenService>((nameof(ITokenService.CreateToken), _ => new AuthToken("token", Now.AddHours(1)))),
            new TestAuthSessions(),
            NoVerificationEmail.Sender(stores));
    }
}
