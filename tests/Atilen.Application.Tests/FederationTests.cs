using System.Reflection;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Common;
using Atilen.Application.Federations;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Competitions;
using Atilen.Domain.Federations;
using Atilen.Domain.Matches;
using Atilen.Domain.Teams;

namespace Atilen.Application.Tests;

// Las federaciones: la nacional y la de cada comunidad autónoma (lista fija, con Ceuta y Melilla). Cada equipo tiene la
// nacional y la de su comunidad (la que elige su club; si no, la de su provincia o su liga; si no, Asturias) y el acuerdo de
// un cambio de horario va a la nacional en las ligas nacionales y a la de la comunidad en las autonómicas.
public class FederationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("Asturias", Community.Asturias)]
    [InlineData("Principado de Asturias", Community.Asturias)]
    [InlineData("Araba/Álava", Community.PaisVasco)]
    [InlineData("Bizkaia", Community.PaisVasco)]
    [InlineData("A Coruña", Community.Galicia)]
    [InlineData("Ourense", Community.Galicia)]
    [InlineData("Illes Balears", Community.Baleares)]
    [InlineData("Santa Cruz de Tenerife", Community.Canarias)]
    [InlineData("Provincia de León", Community.CastillaYLeon)]
    [InlineData("Castilla-La Mancha", Community.CastillaLaMancha)]
    [InlineData("LLEIDA", Community.Cataluna)]
    [InlineData("València", Community.ComunidadValenciana)]
    [InlineData("Región de Murcia", Community.Murcia)]
    [InlineData("Ciudad Autónoma de Ceuta", Community.Ceuta)]
    [InlineData("Melilla", Community.Melilla)]
    [InlineData("Madrid", Community.Madrid)]
    public void A_community_is_found_by_its_name_or_any_of_its_provinces(string text, Community expected) =>
        Assert.Equal(expected, Communities.Find(text));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Nacional")]
    [InlineData("España")]
    [InlineData("Lugar Raro")]
    public void Anything_else_is_no_community(string? text) => Assert.Null(Communities.Find(text));

    [Fact]
    public void The_list_has_the_seventeen_communities_and_ceuta_and_melilla_in_alphabetical_order()
    {
        var list = FederationDirectory.CommunityList;

        Assert.Equal(19, list.Count);
        Assert.Equal(19, list.Select(c => c.Name).Distinct().Count());
        Assert.Contains(list, c => c.Community == Community.Ceuta);
        Assert.Contains(list, c => c.Community == Community.Melilla);
        Assert.Equal("Andalucía", list[0].Name);
        Assert.Equal("Región de Murcia", list[^1].Name);
    }

    [Fact]
    public async Task The_club_choice_wins_then_the_province_then_the_league_and_otherwise_asturias()
    {
        var world = new World();
        var withProvince = world.AddTeam("CD Getafe B", province: "Madrid");
        var inCantabrianLeague = world.AddTeam("Gimnástica B");
        world.Play(inCantabrianLeague, world.RegionalLeague("Cantabria"));
        var unknown = world.AddTeam("Sin datos CF");
        var chosen = world.AddTeam("CD Vallobín", province: "Asturias");
        world.AddClub(chosen).SetCommunity(Community.Galicia);

        var directory = world.Directory();

        Assert.Equal(new CommunityChoice(Community.Madrid, CommunitySource.Province), await directory.CommunityOfTeamAsync(withProvince.Id, default));
        Assert.Equal(new CommunityChoice(Community.Cantabria, CommunitySource.League), await directory.CommunityOfTeamAsync(inCantabrianLeague.Id, default));
        Assert.Equal(new CommunityChoice(Community.Asturias, CommunitySource.Default), await directory.CommunityOfTeamAsync(unknown.Id, default));
        Assert.Equal(new CommunityChoice(Community.Galicia, CommunitySource.Club), await directory.CommunityOfTeamAsync(chosen.Id, default));
    }

    [Fact]
    public async Task A_team_sees_the_national_federation_and_the_one_of_its_community()
    {
        var world = new World();
        var team = world.AddTeam("Real Oviedo Vetusta", province: "Asturias");
        world.Contacts.Add(FederationContact.Create(null, "competiciones@rfef.test", "Comité de Competición", Now));
        world.Contacts.Add(FederationContact.Create(Community.Asturias, "competicion@rffpa.test", null, Now));
        world.Contacts.Add(FederationContact.Create(Community.Madrid, "competicion@rffm.test", null, Now));

        var federations = await world.Directory().ForTeamAsync(team, default);

        Assert.Equal((Community.Asturias, CommunitySource.Province), (federations.Community, federations.CommunitySource));
        Assert.Equal((null, "Federación Nacional (RFEF)", "competiciones@rfef.test", "Comité de Competición"),
            (federations.National.Community, federations.National.Name, federations.National.Email, federations.National.Attention));
        Assert.Equal((Community.Asturias, "Asturias", "competicion@rffpa.test"),
            ((Community?)federations.Regional.Community, federations.Regional.Name, federations.Regional.Email));
    }

    [Fact]
    public async Task The_agreement_goes_to_the_national_federation_in_national_leagues_and_to_the_community_in_regional_ones()
    {
        var world = new World();
        var home = world.AddTeam("CD Vallobín", province: "Asturias");
        var away = world.AddTeam("UD Llanera", province: "Asturias");
        world.Contacts.Add(FederationContact.Create(null, "competiciones@rfef.test", null, Now));
        world.Contacts.Add(FederationContact.Create(Community.Asturias, "competicion@rffpa.test", null, Now));
        world.Contacts.Add(FederationContact.Create(Community.Cantabria, "competicion@rfcf.test", null, Now));

        var national = world.Match(home, away, world.NationalLeague(region: "Asturias"));
        var asturian = world.Match(home, away, world.RegionalLeague("Asturias"));
        var cantabrian = world.Match(home, away, world.RegionalLeague("Cantabria"));
        var unknown = world.Match(home, away, world.RegionalLeague("Lugar Raro", region: "Lugar Raro"));

        var directory = world.Directory();
        Assert.Equal("competiciones@rfef.test", (await directory.ForMatchAsync(national, default)).Contact?.Email);
        Assert.Equal("competicion@rffpa.test", (await directory.ForMatchAsync(asturian, default)).Contact?.Email);
        Assert.Equal("competicion@rfcf.test", (await directory.ForMatchAsync(cantabrian, default)).Contact?.Email);
        // Una liga autonómica que no dice de qué comunidad es: la del equipo de casa.
        var fallback = await directory.ForMatchAsync(unknown, default);
        Assert.Equal((Community.Asturias, "competicion@rffpa.test"), ((Community?)fallback.Community, fallback.Contact?.Email));
        Assert.Equal("Federación Nacional (RFEF)", (await directory.ForMatchAsync(national, default)).Target?.Name);
    }

    [Fact]
    public async Task Without_an_email_the_agreement_has_nowhere_to_go()
    {
        var world = new World();
        var home = world.AddTeam("CD Vallobín", province: "Asturias");
        var away = world.AddTeam("UD Llanera", province: "Asturias");
        world.Contacts.Add(FederationContact.Create(null, "competiciones@rfef.test", null, Now));

        var federation = await world.Directory().ForMatchAsync(world.Match(home, away, world.RegionalLeague("Asturias")), default);

        Assert.False(federation.Configured);
        Assert.Equal(("Asturias", (string?)null), (federation.Target?.Name, federation.Target?.Email));
    }

    [Fact]
    public async Task The_admin_puts_changes_and_removes_the_email_of_the_national_federation_and_of_each_community()
    {
        var world = new World();
        var handler = new SetFederationHandler(world.Directory(), world.ContactStore(), new NoSaves(), new FixedClock(Now));

        await handler.Handle(new SetFederationCommand(null, "competiciones@rfef.test", "Comité de Competición"), default);
        await handler.Handle(new SetFederationCommand(Community.Asturias, "vieja@rffpa.test", null), default);
        var all = await handler.Handle(new SetFederationCommand(Community.Asturias, "competicion@rffpa.test", "  "), default);

        Assert.Equal(("competiciones@rfef.test", "Comité de Competición"), (all.National.Email, all.National.Attention));
        Assert.Equal(19, all.Communities.Count);
        var asturias = Assert.Single(all.Communities, c => c.Email is not null);
        Assert.Equal((Community.Asturias, "competicion@rffpa.test", (string?)null), ((Community?)asturias.Community, asturias.Email, asturias.Attention));

        all = await handler.Handle(new SetFederationCommand(null, null, null), default);
        Assert.Null(all.National.Email);
        Assert.Single(world.Contacts);
    }

    [Fact]
    public async Task A_community_outside_the_list_is_refused()
    {
        var world = new World();
        var handler = new SetFederationHandler(world.Directory(), world.ContactStore(), new NoSaves(), new FixedClock(Now));

        var error = await Assert.ThrowsAsync<NotFoundException>(() => handler.Handle(new SetFederationCommand((Community)99, "a@b.test", null), default));
        Assert.Equal(ErrorCode.FederationCommunityNotFound, error.Code);
        Assert.Throws<DomainException>(() => Club.Register(Guid.NewGuid(), "CD Vallobín", Now).SetCommunity((Community)0));
    }

    [Fact]
    public async Task The_club_sees_the_detected_community_until_it_chooses_another_and_can_go_back()
    {
        var world = new World();
        var team = world.AddTeam("CD Vallobín", province: "Asturias");
        var club = world.AddClub(team);
        world.Contacts.Add(FederationContact.Create(Community.Cantabria, "competicion@rfcf.test", null, Now));
        var user = new ClubUser(club.UserId);

        var seen = await new GetMyClubFederationsHandler(user, world.ClubStore(), world.Directory()).Handle(new GetMyClubFederationsQuery(), default);
        Assert.Equal((Community.Asturias, (Community?)null, Community.Asturias, CommunitySource.Province), (seen.Community, seen.Chosen, seen.Detected, seen.DetectedFrom));

        var set = new SetMyClubCommunityHandler(user, world.ClubStore(), world.Directory(), new NoSaves());
        seen = await set.Handle(new SetMyClubCommunityCommand(Community.Cantabria), default);
        Assert.Equal((Community.Cantabria, (Community?)Community.Cantabria, Community.Asturias, "competicion@rfcf.test"),
            (seen.Community, seen.Chosen, seen.Detected, seen.Regional.Email));
        Assert.Equal(Community.Cantabria, (await world.Directory().CommunityOfTeamAsync(team.Id, default)).Community);

        seen = await set.Handle(new SetMyClubCommunityCommand(null), default);
        Assert.Equal((Community.Asturias, (Community?)null), (seen.Community, seen.Chosen));
        Assert.Equal(19, seen.Communities.Count);
    }

    private sealed class World
    {
        private readonly List<Team> _teams = [];
        private readonly List<Club> _clubs = [];
        private readonly List<Competition> _competitions = [];
        private readonly List<Territory> _territories = [];
        private readonly Dictionary<Guid, Competition> _leagueOfTeam = [];

        public List<FederationContact> Contacts { get; } = [];

        public Team AddTeam(string name, string? province = null)
        {
            var team = Team.Create(name, name[..3], null);
            if (province is not null) team.UpdateProfile(new TeamProfile { Province = province }, Now);
            _teams.Add(team);
            return team;
        }

        public Club AddClub(Team team)
        {
            var club = Club.Register(Guid.NewGuid(), team.Name, Now);
            club.AddTeam(team.Id, Now);
            _clubs.Add(club);
            return club;
        }

        public Competition NationalLeague(string region)
        {
            var competition = Competition.Create("Tercera Federación", "Tercera Federación", CompetitionLevel.National, 5, "2", region, null);
            competition.PlaceIn(Territory.NationalId);
            return Add(competition);
        }

        public Competition RegionalLeague(string territoryName, string? region = null)
        {
            var territory = _territories.FirstOrDefault(t => t.Name == territoryName) ?? Territory.CreateRegion(territoryName);
            if (!_territories.Contains(territory)) _territories.Add(territory);
            var competition = Competition.Create("Primera Asturfútbol", "Primera", CompetitionLevel.Regional, 6, null, region ?? territoryName, null);
            competition.PlaceIn(territory.Id);
            return Add(competition);
        }

        public void Play(Team team, Competition competition) => _leagueOfTeam[team.Id] = competition;

        public Match Match(Team home, Team away, Competition competition)
        {
            var season = competition.AddSeason("2026/2027", new DateOnly(2026, 9, 1), new DateOnly(2027, 6, 30), null);
            return Domain.Matches.Match.Schedule(season.Id, 10, home.Id, away.Id, Now.AddDays(7), null, null);
        }

        private Competition Add(Competition competition)
        {
            _competitions.Add(competition);
            return competition;
        }

        public FederationDirectory Directory() =>
            new(ContactStore(), ClubStore(), TeamStore(), CompetitionStore(), TerritoryStore());

        public IFederationContactStore ContactStore() => Stub<IFederationContactStore>((method, args) => method switch
        {
            nameof(IFederationContactStore.GetAsync) => Task.FromResult(Contacts.FirstOrDefault(c => c.Community == (Community?)args![0])),
            nameof(IFederationContactStore.GetAllAsync) => Task.FromResult<IReadOnlyList<FederationContact>>(Contacts.ToList()),
            nameof(IFederationContactStore.Add) => Add(Contacts, (FederationContact)args![0]!),
            nameof(IFederationContactStore.Remove) => Contacts.Remove((FederationContact)args![0]!),
            _ => throw new NotSupportedException(method),
        });

        public IClubStore ClubStore() => Stub<IClubStore>((method, args) => method switch
        {
            nameof(IClubStore.GetByTeamAsync) => Task.FromResult(_clubs.FirstOrDefault(c => c.Manages((Guid)args![0]!))),
            nameof(IClubStore.GetByUserIdAsync) => Task.FromResult(_clubs.FirstOrDefault(c => c.UserId == (Guid)args![0]!)),
            _ => throw new NotSupportedException(method),
        });

        private ITeamStore TeamStore() => Stub<ITeamStore>((method, args) => method switch
        {
            nameof(ITeamStore.GetByIdAsync) => Task.FromResult(_teams.FirstOrDefault(t => t.Id == (Guid)args![0]!)),
            _ => throw new NotSupportedException(method),
        });

        private ICompetitionStore CompetitionStore() => Stub<ICompetitionStore>((method, args) => method switch
        {
            nameof(ICompetitionStore.GetBySeasonAsync) => Task.FromResult(_competitions.FirstOrDefault(c => c.Seasons.Any(s => s.Id == (Guid)args![0]!))),
            nameof(ICompetitionStore.GetByTeamAsync) => Task.FromResult(_leagueOfTeam.GetValueOrDefault((Guid)args![0]!)),
            _ => throw new NotSupportedException(method),
        });

        private ITerritoryStore TerritoryStore() => Stub<ITerritoryStore>((method, _) => method switch
        {
            nameof(ITerritoryStore.GetAllAsync) => Task.FromResult<IReadOnlyList<Territory>>(_territories.ToList()),
            _ => throw new NotSupportedException(method),
        });

        private static object? Add<T>(List<T> list, T item)
        {
            list.Add(item);
            return null;
        }
    }

    private sealed record ClubUser(Guid? UserId) : ICurrentUser
    {
        public bool IsAuthenticated => true;
        public AccountType? AccountType => Abstractions.Identity.AccountType.Club;
        public Guid? PlayerId => null;
        public Guid? CoachId => null;
        public Guid? ClubId => null;
    }

    private sealed class NoSaves : IUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static T Stub<T>(Func<string, object?[]?, object?> call) where T : class
    {
        var result = DispatchProxy.Create<T, PlayerInvitationTests.StoreProxy>();
        ((PlayerInvitationTests.StoreProxy)(object)result).Call = call;
        return result;
    }
}
