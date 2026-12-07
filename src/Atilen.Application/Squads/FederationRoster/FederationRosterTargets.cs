using System.Globalization;
using Atilen.Application.Abstractions.Federations;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.OfficialSheets;
using Atilen.Application.Common;
using Atilen.Application.Federations;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Competitions;
using Atilen.Domain.Federations;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;

namespace Atilen.Application.Squads.FederationRoster;

// La plantilla, su equipo y la federación de la comunidad del equipo, con la fuente que lee sus fichas (si la hay).
internal sealed record FederationRosterTarget(
    Squad Squad, Team Team, Competition? Competition, Community Community, IFederationRosterSource? Source, FederationRosterAvailability Availability)
{
    public string CommunityName => Communities.NameOf(Community);

    public FederationRosterSourceDto ToDto() => new(Community, CommunityName, Availability, Competition?.Category);

    // La fuente, o el motivo por el que no se pueden traer las fichas.
    public IFederationRosterSource EnsureAvailable() => Availability switch
    {
        FederationRosterAvailability.Available => Source!,
        FederationRosterAvailability.NoSource => throw new DomainException(ErrorCode.FederationRosterNoSource, CommunityName),
        FederationRosterAvailability.PastSeason => throw new DomainException(ErrorCode.FederationRosterPastSeason),
        FederationRosterAvailability.NotPublished => throw new DomainException(ErrorCode.FederationRosterNotPublished, CommunityName, Competition?.Category ?? string.Empty),
        _ => throw new DomainException(ErrorCode.FederationRosterTeamNotLinked, CommunityName),
    };
}

// Elige la federación de la que se traen las fichas de una plantilla: la de la comunidad de su equipo (la que eligió su
// club o, si no, la de la provincia de su ficha o la de su liga: la 3ª RFEF · Grupo 2 es nacional, pero sus fichas son
// de la federación asturiana). Cada federación es una IFederationRosterSource; sin la suya, no se importa.
internal sealed class FederationRosterTargets(
    ICurrentUser currentUser,
    ISquadStore squads,
    IClubStore clubs,
    ITeamStore teams,
    ICompetitionStore competitions,
    FederationDirectory federations,
    IEnumerable<IFederationRosterSource> sources,
    TimeProvider clock)
{
    public async Task<FederationRosterTarget> ForSquadAsync(Guid squadId, CancellationToken cancellationToken)
    {
        var squad = await Resolvers.SquadForStaffAsync(squads, currentUser, clubs, squadId, clock, cancellationToken);
        var team = await teams.GetByIdAsync(squad.TeamId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.TeamNotFound, squad.TeamId);
        var competition = await competitions.GetBySeasonAsync(squad.SeasonId, cancellationToken);
        var community = (await federations.CommunityOfTeamAsync(team.Id, cancellationToken)).Community;
        var source = sources.FirstOrDefault(s => s.Community == community);

        return new FederationRosterTarget(squad, team, competition, community, source, Availability(squad, team, competition, source));
    }

    // Las fichas del equipo en la federación. Lo que no deja la web (sus límites o un fallo) llega como «no disponible
    // ahora» con la hora a partir de la que se puede volver a intentar, nunca como un error de la app.
    public async Task<IReadOnlyList<string>> ReadPlayersAsync(FederationRosterTarget target, TimeSpan maxAge, CancellationToken cancellationToken)
    {
        var source = target.EnsureAvailable();
        IReadOnlyList<string>? players;
        try
        {
            players = await source.GetPlayersAsync(target.Team, maxAge, cancellationToken);
        }
        catch (ProviderThrottledException ex) when (ex.RetryAt is { } retryAt)
        {
            throw new ServiceUnavailableException(ErrorCode.FederationRosterBusy, When(retryAt, clock.GetUtcNow()));
        }
        catch (HttpRequestException)
        {
            throw new ServiceUnavailableException(ErrorCode.FederationRosterUnreachable);
        }

        return players ?? throw new DomainException(ErrorCode.FederationRosterTeamNotFound, target.CommunityName);
    }

    private static FederationRosterAvailability Availability(Squad squad, Team team, Competition? competition, IFederationRosterSource? source)
    {
        if (source is null) return FederationRosterAvailability.NoSource;
        if (competition?.Seasons.FirstOrDefault(s => s.Id == squad.SeasonId) is not { IsCurrent: true }) return FederationRosterAvailability.PastSeason;
        if (!source.Publishes(competition.Category)) return FederationRosterAvailability.NotPublished;
        return source.Knows(team) ? FederationRosterAvailability.Available : FederationRosterAvailability.TeamNotLinked;
    }

    // «las 22:40» si es hoy (hora de España); si no, «el 08/12 a las 07:00».
    internal static string When(DateTimeOffset at, DateTimeOffset now)
    {
        var local = SpainTime.Local(at);
        var time = local.ToString("HH:mm", CultureInfo.InvariantCulture);
        return SpainTime.Today(at) == SpainTime.Today(now)
            ? $"las {time}"
            : $"el {local.ToString("dd/MM", CultureInfo.InvariantCulture)} a las {time}";
    }
}
