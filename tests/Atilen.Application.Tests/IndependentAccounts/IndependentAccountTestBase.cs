using System.Reflection;
using Atilen.Application.Common;
using Atilen.Application.Licensing;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Squads;
using Atilen.Domain.Videos;

namespace Atilen.Application.Tests.IndependentAccounts;

// Las cuentas sin club (jugador o entrenador independiente): su licencia individual abre sus herramientas propias y,
// al entrenador, la previa; nunca lo interno de un club. Y lo propio de cada cuenta no existe para las demás.
public abstract class IndependentAccountTestBase
{
    internal static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    internal static readonly DateOnly Today = SquadAccess.Today(TimeProvider.System);

    private protected readonly Club _club = Club.Register(Guid.NewGuid(), "CD Vallobín", Now);
    private protected readonly Guid _teamId = Guid.NewGuid();
    private protected readonly Squad _squad;
    private protected readonly MatchVideo _video;
    private protected int _saves;

    protected IndependentAccountTestBase()
    {
        _club.AddTeam(_teamId, Now);
        _squad = Squad.Open(_teamId, Guid.NewGuid(), Now);
        _video = MatchVideo.Upload(_squad.Id, _teamId, Guid.NewGuid(), _squad.SeasonId, null, VideoPart.Full, "Partido", "partido.mp4", "video/mp4",
            50_000_000, "clave", Now, _club.Id);
    }

    private protected static ILicenseGate Licensed(bool licensed = true) => Fake<ILicenseGate>(
        (nameof(ILicenseGate.EnsureAccountLicenseAsync), _ => licensed ? Task.CompletedTask : Task.FromException(new ForbiddenException(ErrorCode.LicenseAccountRequired))),
        (nameof(ILicenseGate.HasAccountLicenseAsync), _ => Task.FromResult(licensed)));

    private protected IUnitOfWork Unit() => Fake<IUnitOfWork>((nameof(IUnitOfWork.SaveChangesAsync), _ => Task.FromResult(++_saves)));

    internal static object? Run(Action action)
    {
        action();
        return null;
    }

    // Lo que no se configura devuelve vacío (listas vacías, null o el valor por defecto): solo importa lo que la prueba dice.
    internal static T Fake<T>(params (string Method, Func<object?[], object?> Call)[] calls) where T : class
    {
        var fake = DispatchProxy.Create<T, FakeProxy>();
        foreach (var (method, call) in calls)
            ((FakeProxy)(object)fake).Calls[method] = call;
        return fake;
    }
}
