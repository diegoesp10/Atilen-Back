using Atilen.Api.Tests.Isolation.Probes;

namespace Atilen.Api.Tests.Isolation;

// Todas las pruebas de aislamiento, por áreas. El orden cuenta: en cada área, el dueño crea antes de usar y borra al final.
internal static class IsolationProbes
{
    public static IReadOnlyList<Probe> All { get; } =
    [
        .. SquadProbes.All,
        .. TrainingProbes.All,
        .. InjuryProbes.All,
        .. SquadMatchProbes.All,
        .. ClubProbes.All,
        .. BoxOfficeProbes.All,
        .. CoachProbes.All,
        .. AccountProbes.All,
        .. PassProbes.All,
        .. LicensingProbes.All,
        .. MatchProbes.All,
    ];
}
