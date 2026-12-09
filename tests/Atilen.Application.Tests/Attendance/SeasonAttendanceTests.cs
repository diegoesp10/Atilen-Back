using Atilen.Domain.Attendance;

namespace Atilen.Application.Tests.Attendance;

// La taquilla de la temporada: los partidos en casa de cada equipo del club con lo apuntado.
public class SeasonAttendanceTests
{
    [Fact]
    public async Task The_season_lists_only_the_home_matches_with_what_was_recorded_and_the_last_prices()
    {
        var f = new AttendanceFixture();
        await f.Record(f.ClubUser).Handle(new(f.Played.Id, 60, [new(null, "General", 500, 120), new(null, "Socios", 300, 50)], null, null), default);
        // Lo que se apuntó antes de un partido de fuera (antes solo había una taquilla por partido de cualquier lado) no sale.
        f.Attendances.Add(AttendanceFixture.Recorded(f.Club.Id, f.Team.Id, f.Away.Id, 40, f.Clock.GetUtcNow()));

        var season = await f.Get(f.ClubUser).Handle(new(null), default);

        // Del más reciente al más antiguo, solo en casa y sin el cancelado.
        Assert.Equal([f.Upcoming.Id, f.Today.Id, f.Played.Id], season.Matches.Select(m => m.MatchId));
        Assert.Equal([false, false, true], season.Matches.Select(m => m.Recorded));
        Assert.Equal([false, false, true], season.Matches.Select(m => m.Started));
        Assert.Equal([false, true, false], season.Matches.Select(m => m.IsToday));
        Assert.Equal([false, true, false], season.Matches.Select(m => m.CanOpen));
        Assert.Equal([false, true, true], season.Matches.Select(m => m.CanRecord));
        var played = season.Matches.Single(m => m.MatchId == f.Played.Id);
        Assert.Equal((230, 60, 170, 75_000L), (played.Spectators, played.FreeEntries, played.TicketsSold, played.RevenueCents));
        Assert.All(season.Matches.Where(m => !m.Recorded), m => Assert.Equal(((int?)null, 0, 0L), (m.Spectators, m.TicketsSold, m.RevenueCents)));
        // Los tipos y precios de la última taquilla, para proponerlos en la siguiente.
        Assert.Equal([("General", 500), ("Socios", 300)], season.LastTickets.Select(t => (t.Name, t.PriceCents)));
        Assert.Equal([f.Team.Id], season.Teams.Select(t => t.TeamId));
        Assert.Equal("EUR", season.Currency);
    }

    [Fact]
    public async Task A_cancelled_match_is_listed_only_if_it_already_had_its_ticket_office()
    {
        var f = new AttendanceFixture();
        f.Attendances.Add(AttendanceFixture.Recorded(f.Club.Id, f.Team.Id, f.Cancelled.Id, 35, f.Clock.GetUtcNow()));

        var season = await f.Get(f.ClubUser).Handle(new(null), default);

        var cancelled = season.Matches.Single(m => m.MatchId == f.Cancelled.Id);
        Assert.Equal((true, 35, false, false), (cancelled.Recorded, cancelled.Spectators, cancelled.CanOpen, cancelled.CanRecord));
    }

    [Fact]
    public async Task Every_team_of_the_club_licence_is_listed_in_the_club_order_with_its_league_and_each_one_has_its_own_matches()
    {
        var f = new AttendanceFixture();
        // Un filial vinculado después, todavía sin liga: sale igual (sus partidos propios se llevan) y detrás del primer equipo.
        var filial = f.AddClubTeam("CD Vallobín B", AttendanceFixture.Start.AddDays(1));
        f.WithoutLeague.Add(filial.Id);
        var friendly = await f.CreateOwn(f.ClubUser).Handle(new(filial.Id, OwnMatchKind.Friendly, "UD Llanera", null, AttendanceFixture.Start.AddDays(3), null), default);

        var club = await f.Get(f.ClubUser).Handle(new(null), default);

        Assert.Equal([(f.Team.Id, "CD Vallobín", "VAL", "Liga"), (filial.Id, "CD Vallobín B", "VAL", (string?)null)],
            club.Teams.Select(t => (t.TeamId, t.TeamName, t.ShortName, t.CompetitionName)));
        Assert.Contains(club.Matches, m => m.MatchId == friendly.MatchId && m.TeamId == filial.Id);
        Assert.Contains(club.Matches, m => m.MatchId == f.Played.Id && m.TeamId == f.Team.Id);

        // Con un equipo elegido, solo sus partidos, pero la lista de equipos sigue entera para cambiar de uno a otro.
        var ofFilial = await f.Get(f.ClubUser).Handle(new(filial.Id), default);
        Assert.Equal([friendly.MatchId], ofFilial.Matches.Select(m => m.MatchId));
        Assert.Equal([f.Team.Id, filial.Id], ofFilial.Teams.Select(t => t.TeamId));
        var ofFirst = await f.Get(f.ClubUser).Handle(new(f.Team.Id), default);
        Assert.DoesNotContain(ofFirst.Matches, m => m.TeamId == filial.Id);
        Assert.Equal(2, ofFirst.Teams.Count);
    }
}
