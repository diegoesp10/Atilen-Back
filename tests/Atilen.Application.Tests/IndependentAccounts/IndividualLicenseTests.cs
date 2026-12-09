using Atilen.Application.Common;
using Atilen.Application.Licensing;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Licensing;
using Atilen.Domain.Passes;
using Atilen.Domain.Players;
using Atilen.Domain.Squads;
using Atilen.Domain.Videos;

namespace Atilen.Application.Tests.IndependentAccounts;

// La licencia individual de una cuenta sin club: qué abre, la prueba gratis y qué se cierra cuando acaba.
public class IndividualLicenseTests : IndependentAccountTestBase
{
    private readonly List<AccountLicense> _added = [];

    [Fact]
    public async Task The_individual_license_of_a_coach_opens_the_own_tools_but_never_the_data_of_a_club()
    {
        var coachId = Guid.NewGuid();
        var user = new Account(CoachId: coachId);
        var gate = Gate(coachLicense: AccountLicense.StartForCoach(coachId, Today, 30, Now));

        Assert.True(await gate.HasAccountLicenseAsync(user, default));
        Assert.False(await gate.IsViewerLicensedAsync(user, default));

        var squad = await Assert.ThrowsAsync<ForbiddenException>(() => gate.EnsureSquadAccessAsync(_squad.Id, user, default));
        Assert.Equal(ErrorCode.LicenseViewerRequired, squad.Code);
        var video = await Assert.ThrowsAsync<ForbiddenException>(() => gate.EnsureVideoAccessAsync(_video.Id, user, default));
        Assert.Equal(ErrorCode.LicenseViewerRequired, video.Code);
    }

    [Fact]
    public async Task The_individual_license_of_a_player_opens_nothing_of_any_squad()
    {
        var playerId = Guid.NewGuid();
        var user = new Account(PlayerId: playerId);
        var gate = Gate(playerLicense: AccountLicense.StartForPlayer(playerId, Today, 30, Now));

        Assert.True(await gate.HasAccountLicenseAsync(user, default));
        Assert.False(await gate.IsViewerLicensedAsync(user, default));

        var squad = await Assert.ThrowsAsync<ForbiddenException>(() => gate.EnsureSquadAccessAsync(_squad.Id, user, default));
        Assert.Equal(ErrorCode.LicenseViewerRequired, squad.Code);
    }

    [Fact]
    public async Task When_the_trial_ends_without_paying_the_own_tools_close()
    {
        var coachId = Guid.NewGuid();
        var user = new Account(CoachId: coachId);
        var gate = Gate(coachLicense: AccountLicense.StartForCoach(coachId, Today.AddDays(-40), 30, Now));

        Assert.False(await gate.HasAccountLicenseAsync(user, default));
        var error = await Assert.ThrowsAsync<ForbiddenException>(() => gate.EnsureAccountLicenseAsync(user, default));
        Assert.Equal(ErrorCode.LicenseAccountRequired, error.Code);
    }

    [Fact]
    public async Task Who_was_already_in_the_app_and_has_no_club_starts_the_trial_the_first_day_it_is_needed()
    {
        var coachId = Guid.NewGuid();

        Assert.True(await Gate().HasAccountLicenseAsync(new Account(CoachId: coachId), default));

        var trial = Assert.Single(_added);
        Assert.Equal(LicenseHolder.Coach, trial.Holder);
        Assert.Equal(coachId, trial.CoachId);
        Assert.Equal(1, _saves);
    }

    private LicenseGate Gate(AccountLicense? coachLicense = null, AccountLicense? playerLicense = null) => new(
        Fake<ILicenseStore>(
            (nameof(ILicenseStore.GetByClubAsync), _ => Task.FromResult<AccountLicense?>(AccountLicense.StartForClub(_club.Id, Today, 30, Now))),
            (nameof(ILicenseStore.GetByCoachAsync), _ => Task.FromResult(coachLicense)),
            (nameof(ILicenseStore.GetByPlayerAsync), _ => Task.FromResult(playerLicense)),
            (nameof(ILicenseStore.Add), args => Run(() => _added.Add((AccountLicense)args[0]!)))),
        Fake<IClubStore>((nameof(IClubStore.GetByTeamAsync), _ => Task.FromResult<Club?>(_club))),
        Fake<ISquadStore>(
            (nameof(ISquadStore.GetByIdAsync), _ => Task.FromResult<Squad?>(_squad)),
            (nameof(ISquadStore.GetAccessAsync), _ => Task.FromResult<SquadAccessRow?>(new SquadAccessRow(_squad.Id, _teamId, _squad.SeasonId, false, false, false)))),
        Fake<IMatchVideoStore>((nameof(IMatchVideoStore.GetByIdAsync), _ => Task.FromResult<MatchVideo?>(_video))),
        Fake<IMatchPassStore>(),
        Fake<IPlayerStore>(),
        Unit(),
        Fake<ILicensingCatalog>((nameof(ILicensingCatalog.GetAsync), _ => Task.FromResult(LicensingSettings.CreateDefault(Now)))),
        TimeProvider.System);
}
