using System.Reflection;
using Atilen.Application.Squads.FederationRoster;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Players;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using Atilen.Infrastructure.OfficialSheets.Asturfutbol;

namespace Atilen.Application.Tests;

// Las fichas de la federación de la comunidad del equipo: se leen de la ficha del equipo en su web (Asturias,
// asturfutbol.es) y se comparan con la plantilla. La misma persona nunca da una segunda ficha, quien está de baja no
// vuelve a entrar y toda ficha nueva entra con la posición que elige el cuerpo técnico y sin dorsal.
public class FederationRosterTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 20, 0, 0, TimeSpan.Zero);

    private readonly Guid _teamId = Guid.NewGuid();
    private readonly Guid _seasonId = Guid.NewGuid();

    private static string Fixture(string name)
    {
        var assembly = Assembly.GetExecutingAssembly();
        var resource = assembly.GetManifestResourceNames().Single(n => n.EndsWith("Fixtures." + name, StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(resource)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    // ------------------------------------------------------------------ la ficha del equipo en asturfutbol.es

    [Fact]
    public void Reads_the_players_table_of_the_team_page_without_the_staff_or_the_contact_details()
    {
        var players = AsturfutbolPages.ParseTeamPlayers(Fixture("equipo-plantilla.html"));

        Assert.NotNull(players);
        Assert.Equal(
            [
                "ALONSO CRIADO, MARCOS", "ÁLVAREZ ÁLVAREZ, MATEO JOSÉ", "CABAL GONZALEZ, IGNACIO", "CUEVA VILABOY, ALEJANDRO",
                "FERNANDEZ PEÑA FERNANDEZ, MIGUEL", "GARCIA LOPEZ, JUAN", "Hugo", "IBAÑEZ SOTO, ALDO FABIAN", "PAREDES RIVERA, LUCAS",
            ],
            players);
        Assert.DoesNotContain(players, p => p.Contains("EJEMPLO", StringComparison.Ordinal) || p.Contains("&nbsp;", StringComparison.Ordinal));
    }

    [Fact]
    public void A_page_without_players_table_is_not_a_team_page_and_an_empty_table_is_a_team_without_players()
    {
        Assert.Null(AsturfutbolPages.ParseTeamPlayers("<html><body><h1>No se ha encontrado</h1></body></html>"));

        const string empty = """
            <table class="table"> <thead class=thead-dark> <tr> <th> <i class="fa fa-users"></i> &nbsp;&nbsp;Jugadores (0) </th> </tr> </thead> </table>
            """;
        Assert.Empty(AsturfutbolPages.ParseTeamPlayers(empty)!);
    }

    [Fact]
    public void The_asturian_federation_knows_the_teams_linked_from_its_sheets_and_not_the_first_or_second_rfef()
    {
        var source = new AsturfutbolRosterSource(null!, Microsoft.Extensions.Options.Options.Create(new OfficialSheetOptions()));
        var linked = Team.Create("CD Ejemplo", "Ejemplo", null);
        linked.LinkOfficial(ExternalRef.Create(AsturfutbolOfficialSheetProvider.Name, "3597"));
        var fromOtherWeb = Team.Create("CD Otro", "Otro", null);
        fromOtherWeb.LinkOfficial(ExternalRef.Create("otra-web", "3597"));

        Assert.Equal(Domain.Federations.Community.Asturias, source.Community);
        Assert.True(source.Knows(linked));
        Assert.False(source.Knows(fromOtherWeb));
        Assert.False(source.Knows(Team.Create("CD Sin enlazar", "Sin enlazar", null)));
        Assert.True(source.Publishes("1ª AsturFútbol"));
        Assert.True(source.Publishes("3ª RFEF"));
        Assert.False(source.Publishes("1ª RFEF"));
        Assert.False(source.Publishes("2ª RFEF"));
    }

    // ------------------------------------------------------------------ fichas nuevas frente a la plantilla

    [Fact]
    public void Only_the_people_missing_from_the_squad_are_new_with_the_official_name_in_squad_order()
    {
        var squad = Squad.Open(_teamId, _seasonId, Now);
        squad.AddPlayer("Lucas Paredes Rivera", Position.Forward, null, null, Now);

        var result = FederationRosterComparison.Compare(["PAREDES RIVERA, LUCAS", "FERNANDEZ PEÑA FERNANDEZ, MIGUEL", "DE LA FUENTE DEL RIO, JOSE"], squad.Players, []);

        Assert.Equal(3, result.Published);
        Assert.Equal(1, result.AlreadyIn);
        Assert.Equal(["Miguel Fernandez Peña Fernandez", "Jose de la Fuente del Rio"], result.New.Select(c => c.FullName));
        Assert.All(result.New, c => Assert.Null(c.SuggestedPosition));
    }

    [Fact]
    public void The_same_person_under_a_nickname_a_shorter_name_or_by_surnames_is_already_in_the_squad()
    {
        var squad = Squad.Open(_teamId, _seasonId, Now);
        squad.AddPlayer("Nacho Cabal", Position.Forward, null, null, Now);
        squad.AddPlayer("Álex Cueva", Position.Midfielder, null, null, Now);
        squad.AddPlayer("Mateo Álvarez", Position.Defender, null, null, Now);
        squad.AddPlayer("Fernández Peña", Position.Goalkeeper, null, null, Now);

        var result = FederationRosterComparison.Compare(
            ["CABAL GONZALEZ, IGNACIO", "CUEVA VILABOY, ALEJANDRO", "ALVAREZ ALVAREZ, MATEO JOSE", "FERNANDEZ PEÑA FERNANDEZ, MIGUEL"],
            squad.Players, []);

        Assert.Equal(4, result.AlreadyIn);
        Assert.Empty(result.New);
    }

    [Fact]
    public void Another_second_surname_is_another_person()
    {
        var squad = Squad.Open(_teamId, _seasonId, Now);
        squad.AddPlayer("Juan García López", Position.Defender, null, null, Now);

        var result = FederationRosterComparison.Compare(["GARCIA PEREZ, JUAN"], squad.Players, []);

        Assert.Equal("Juan Garcia Perez", Assert.Single(result.New).FullName);
    }

    [Fact]
    public void A_player_who_left_is_listed_apart_and_never_offered_again()
    {
        var squad = Squad.Open(_teamId, _seasonId, Now);
        var gone = squad.AddPlayer("Marco Huelga", Position.Midfielder, null, null, Now);
        squad.RemovePlayer(gone.Id, Now);

        var result = FederationRosterComparison.Compare(["HUELGA ONIS, MARCO"], squad.Players, []);

        Assert.Empty(result.New);
        Assert.Equal(0, result.AlreadyIn);
        Assert.Same(gone, Assert.Single(result.Left));
    }

    [Fact]
    public void A_player_whose_name_the_club_changed_is_found_through_his_published_card()
    {
        var squad = Squad.Open(_teamId, _seasonId, Now);
        var card = Entry("Roberto Toral Gómez", Position.Defender);
        squad.AddPlayer("Tito", Position.Defender, null, card.Id, Now);

        var result = FederationRosterComparison.Compare(["TORAL GOMEZ, ROBERTO"], squad.Players, [card]);

        Assert.Equal(1, result.AlreadyIn);
        Assert.Empty(result.New);
    }

    [Fact]
    public void The_published_card_proposes_the_position_and_is_linked_only_when_it_fits_one_person()
    {
        var squad = Squad.Open(_teamId, _seasonId, Now);
        var cards = new[] { Entry("Alfonso Cosío", Position.Goalkeeper), Entry("Pablo García", Position.Forward) };

        var result = FederationRosterComparison.Compare(
            ["COSIO GONZALEZ, ALFONSO", "GARCIA MAZO, PABLO", "GARCIA MARTINEZ, PABLO"], squad.Players, cards);

        var cosio = result.New.Single(c => c.FullName == "Alfonso Cosio Gonzalez");
        Assert.Equal(Position.Goalkeeper, cosio.SuggestedPosition);
        Assert.Equal(cards[0].Id, cosio.RosterEntryId);
        Assert.All(result.New.Where(c => c.FullName.StartsWith("Pablo", StringComparison.Ordinal)), c =>
        {
            Assert.Null(c.SuggestedPosition);
            Assert.Null(c.RosterEntryId);
        });
    }

    [Fact]
    public void A_card_already_in_the_squad_is_not_proposed_to_someone_else()
    {
        var squad = Squad.Open(_teamId, _seasonId, Now);
        var card = Entry("Pablo García", Position.Forward);
        squad.AddPlayer("Pablo García Mazo", Position.Forward, null, card.Id, Now);

        var result = FederationRosterComparison.Compare(["GARCIA MAZO, PABLO", "GARCIA MARTINEZ, PABLO"], squad.Players, [card]);

        var other = Assert.Single(result.New);
        Assert.Equal("Pablo Garcia Martinez", other.FullName);
        Assert.Null(other.RosterEntryId);
    }

    [Fact]
    public void A_squad_card_that_fits_two_federation_people_leaves_both_unclear_and_none_is_offered()
    {
        var squad = Squad.Open(_teamId, _seasonId, Now);
        var shortName = squad.AddPlayer("Pablo García", Position.Forward, null, null, Now);

        var result = FederationRosterComparison.Compare(["GARCIA MAZO, PABLO", "GARCIA MARTINEZ, PABLO"], squad.Players, []);

        Assert.Empty(result.New);
        Assert.Equal(0, result.AlreadyIn);
        Assert.Equal(["Pablo Garcia Mazo", "Pablo Garcia Martinez"], result.Unclear.Select(u => u.FullName));
        Assert.All(result.Unclear, u => Assert.Same(shortName, u.Player));
    }

    [Fact]
    public void Once_a_full_name_has_its_owner_the_short_one_is_resolved_by_elimination()
    {
        var squad = Squad.Open(_teamId, _seasonId, Now);
        squad.AddPlayer("Pablo García", Position.Forward, null, null, Now);
        squad.AddPlayer("Pablo García Mazo", Position.Defender, null, null, Now);

        var result = FederationRosterComparison.Compare(["GARCIA MAZO, PABLO", "GARCIA MARTINEZ, PABLO"], squad.Players, []);

        Assert.Equal(2, result.AlreadyIn);
        Assert.Empty(result.New);
        Assert.Empty(result.Unclear);
    }

    [Fact]
    public void Someone_in_the_squad_with_the_same_first_surname_and_unmatched_is_a_possible_match()
    {
        var squad = Squad.Open(_teamId, _seasonId, Now);
        squad.AddPlayer("Tito Rueda", Position.Goalkeeper, null, null, Now);
        squad.AddPlayer("Pablo Martínez Rodríguez", Position.Defender, null, null, Now);

        var result = FederationRosterComparison.Compare(["RUEDA GARCIA, ALFONSO", "MARTINEZ RODRIGUEZ, PABLO", "MARTINEZ IBAÑEZ, ALDO"], squad.Players, []);

        Assert.Equal("Tito Rueda", result.New.Single(c => c.FullName == "Alfonso Rueda Garcia").PossibleMatch);
        Assert.Null(result.New.Single(c => c.FullName == "Aldo Martinez Ibañez").PossibleMatch);
    }

    [Fact]
    public void A_given_name_alone_is_already_in_if_someone_has_it_and_otherwise_new_but_flagged()
    {
        var squad = Squad.Open(_teamId, _seasonId, Now);
        squad.AddPlayer("Hugo Ruano", Position.Midfielder, null, null, Now);

        var known = FederationRosterComparison.Compare(["Hugo"], squad.Players, []);
        var unknown = FederationRosterComparison.Compare(["Mateo"], squad.Players, []);

        Assert.Equal(1, known.AlreadyIn);
        Assert.Empty(known.New);
        var mateo = Assert.Single(unknown.New);
        Assert.True(mateo.GivenNameOnly);
        Assert.Null(mateo.PossibleMatch);
    }

    [Fact]
    public void The_same_person_twice_in_the_federation_list_is_one_candidate_with_the_fuller_name()
    {
        var squad = Squad.Open(_teamId, _seasonId, Now);

        var result = FederationRosterComparison.Compare(["PAREDES, LUCAS", "PAREDES RIVERA, LUCAS", "  "], squad.Players, []);

        Assert.Equal(1, result.Published);
        Assert.Equal("Lucas Paredes Rivera", Assert.Single(result.New).FullName);
    }

    // ------------------------------------------------------------------ alta de una ficha de la federación

    [Fact]
    public void A_federation_card_enters_with_its_position_without_shirt_number_and_marked_as_federation()
    {
        var squad = Squad.Open(_teamId, _seasonId, Now);
        var card = Entry("Alfonso Cosío", Position.Goalkeeper);

        var player = squad.AddFederationPlayer("Alfonso Cosio Gonzalez", Position.Defender, card.Id, Now);

        Assert.Equal(Position.Defender, player.Position);
        Assert.Null(player.ShirtNumber);
        Assert.Equal(card.Id, player.RosterEntryId);
        Assert.Equal(SquadPlayerSource.Federation, player.Source);
    }

    [Fact]
    public void The_same_person_never_gets_a_second_card_and_one_who_left_is_reinstated_instead()
    {
        var squad = Squad.Open(_teamId, _seasonId, Now);
        squad.AddPlayer("Lucas Paredes", Position.Forward, null, null, Now);
        var gone = squad.AddPlayer("Marco Huelga", Position.Midfielder, null, null, Now);
        squad.RemovePlayer(gone.Id, Now);

        var duplicate = Assert.Throws<DomainException>(() => squad.AddFederationPlayer("Lucas Paredes Rivera", Position.Forward, null, Now));
        var left = Assert.Throws<DomainException>(() => squad.AddFederationPlayer("Marco Huelga Onis", Position.Midfielder, null, Now));

        Assert.Equal(ErrorCode.SquadPlayerDuplicate, duplicate.Code);
        Assert.Equal(ErrorCode.SquadPlayerLeftExists, left.Code);
        Assert.Equal(2, squad.Players.Count);
    }

    [Fact]
    public void Players_added_by_hand_or_from_the_published_roster_keep_saying_so()
    {
        var squad = Squad.Open(_teamId, _seasonId, Now);
        var card = Entry("Hugo Ruano", Position.Midfielder);

        Assert.Equal(SquadPlayerSource.Manual, squad.AddPlayer("Diego Ejemplo", Position.Defender, null, null, Now).Source);
        Assert.Equal(SquadPlayerSource.PublishedRoster, squad.AddPlayer(card.FullName, card.Position, null, card.Id, Now).Source);
    }

    // ------------------------------------------------------------------ cuándo se puede volver a intentar

    [Fact]
    public void The_retry_time_is_said_in_spanish_time_with_the_day_when_it_is_not_today()
    {
        var evening = new DateTimeOffset(2026, 12, 7, 19, 0, 0, TimeSpan.Zero);

        Assert.Equal("las 21:40", FederationRosterTargets.When(new DateTimeOffset(2026, 12, 7, 20, 40, 0, TimeSpan.Zero), evening));
        Assert.Equal("el 08/12 a las 07:00", FederationRosterTargets.When(new DateTimeOffset(2026, 12, 8, 6, 0, 0, TimeSpan.Zero), evening));
    }

    private RosterEntry Entry(string name, Position? position) => RosterEntry.Create(_teamId, _seasonId, name, position, null, Now);
}
