using System.Globalization;
using Atilen.Domain.Clubs;
using Atilen.Domain.Competitions;
using Atilen.Domain.Federations;
using Atilen.Domain.Matches;
using Atilen.Domain.Teams;

namespace Atilen.Application.Federations;

public sealed record CommunityChoice(Community Community, CommunitySource Source);

// La federación a la que va lo de un partido: la nacional (Community null) para las ligas nacionales y la de la comunidad
// para las autonómicas, con su correo si el administrador lo ha puesto. Sin liga, ninguna.
internal sealed record MatchFederation(Competition? Competition, Community? Community, FederationContact? Contact)
{
    public string? CompetitionName => Competition?.Name;
    public bool Configured => Contact is not null;
    public string? Addressee => Contact is null ? null : Contact.Name ?? Contact.Email;
    public FederationDto? Target => Competition is null ? null : FederationDto.Of(Community, Contact);
}

// Quién es la federación de cada cual: la nacional y la de su comunidad, con lo que ha puesto el administrador.
internal sealed class FederationDirectory(
    IFederationContactStore contacts, IClubStore clubs, ITeamStore teams, ICompetitionStore competitions, ITerritoryStore territories)
{
    private static readonly StringComparer Alphabetical = StringComparer.Create(CultureInfo.GetCultureInfo("es-ES"), CompareOptions.IgnoreCase);

    public static IReadOnlyList<CommunityDto> CommunityList { get; } = Communities.All
        .Select(c => new CommunityDto(c, Communities.NameOf(c)))
        .OrderBy(c => c.Name, Alphabetical)
        .ToList();

    public async Task<FederationsDto> AllAsync(CancellationToken cancellationToken)
    {
        var all = (await contacts.GetAllAsync(cancellationToken)).ToList();
        var national = all.FirstOrDefault(c => c.IsNational);
        var byCommunity = all.Where(c => c.Community is not null).ToDictionary(c => c.Community!.Value);
        return new FederationsDto(
            FederationDto.Of(null, national),
            CommunityList.Select(c => FederationDto.Of(c.Community, byCommunity.GetValueOrDefault(c.Community))).ToList());
    }

    public async Task<FederationDto> FederationAsync(Community? community, CancellationToken cancellationToken) =>
        FederationDto.Of(community, await contacts.GetAsync(community, cancellationToken));

    public async Task<TeamFederationsDto> ForTeamAsync(Team team, CancellationToken cancellationToken)
    {
        var choice = await CommunityOfTeamAsync(team.Id, cancellationToken);
        return new TeamFederationsDto(
            team.Id, team.Name, choice.Community, choice.Source,
            await FederationAsync(null, cancellationToken),
            await FederationAsync(choice.Community, cancellationToken));
    }

    // La comunidad de un equipo: la que ha elegido su club; si no, la de la provincia de su ficha o la de su liga; si no,
    // Asturias.
    public async Task<CommunityChoice> CommunityOfTeamAsync(Guid teamId, CancellationToken cancellationToken)
    {
        if (await clubs.GetByTeamAsync(teamId, cancellationToken) is { Community: { } chosen })
            return new CommunityChoice(chosen, CommunitySource.Club);
        return await DetectAsync(teamId, cancellationToken) ?? new CommunityChoice(Communities.Default, CommunitySource.Default);
    }

    // La que sale sola para un club: la del primero de sus equipos (por orden de alta) del que se sabe algo.
    public async Task<CommunityChoice> DetectForClubAsync(Club club, CancellationToken cancellationToken)
    {
        foreach (var team in club.Teams.OrderBy(t => t.AddedAt))
            if (await DetectAsync(team.TeamId, cancellationToken) is { } found)
                return found;
        return new CommunityChoice(Communities.Default, CommunitySource.Default);
    }

    public async Task<MatchFederation> ForMatchAsync(Match match, CancellationToken cancellationToken)
    {
        var competition = await competitions.GetBySeasonAsync(match.SeasonId, cancellationToken);
        if (competition is null) return new MatchFederation(null, null, null);

        var territory = await TerritoryAsync(competition.TerritoryId, cancellationToken);
        Community? community = competition.TerritoryId == Territory.NationalId || territory?.Kind == TerritoryKind.National
            ? null
            : Communities.Find(territory?.Name)
                ?? Communities.Find(competition.Region)
                ?? (await CommunityOfTeamAsync(match.HomeTeamId, cancellationToken)).Community;
        return new MatchFederation(competition, community, await contacts.GetAsync(community, cancellationToken));
    }

    private async Task<CommunityChoice?> DetectAsync(Guid teamId, CancellationToken cancellationToken)
    {
        var team = await teams.GetByIdAsync(teamId, cancellationToken);
        if (Communities.Find(team?.Profile.Province) is { } byProvince)
            return new CommunityChoice(byProvince, CommunitySource.Province);

        if (await competitions.GetByTeamAsync(teamId, null, cancellationToken) is { } competition)
        {
            // Donde se juega (la 3.ª RFEF · Grupo 2 es nacional y asturiana) o, si no lo dice, quién la organiza.
            var byLeague = Communities.Find(competition.Region) ?? Communities.Find((await TerritoryAsync(competition.TerritoryId, cancellationToken))?.Name);
            if (byLeague is { } league) return new CommunityChoice(league, CommunitySource.League);
        }
        return null;
    }

    private async Task<Territory?> TerritoryAsync(Guid territoryId, CancellationToken cancellationToken) =>
        (await territories.GetAllAsync(cancellationToken)).FirstOrDefault(t => t.Id == territoryId);
}
