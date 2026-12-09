using Atilen.Application.Trainings;
using Atilen.Domain.Matches;
using Atilen.Domain.OfficialSheets;
using Atilen.Domain.Squads;
using Atilen.Domain.Trainings;
using static Atilen.Application.Tests.Trainings.TrainingFixture;

namespace Atilen.Application.Tests.Trainings;

// La agenda de la plantilla: entrenamientos, partidos y quién no puede jugar el siguiente.
public class SquadAgendaTests
{
    [Fact]
    public async Task The_agenda_tells_trainings_from_matches_and_what_is_already_done()
    {
        var f = new TrainingFixture();
        await f.Plan().Handle(new(f.Squad.Id, TrainingKind.Season, null, Now.AddDays(1), 90, null, null, [], [], null), default);
        await f.SaveCallUp().Handle(new(f.Squad.Id, f.Upcoming.Id, [f.Pelayo.Id], null, null, null, null, Publish: false), default);
        f.Clock.Advance(TimeSpan.FromDays(2));
        var from = DateOnly.FromDateTime(Now.AddDays(-7).DateTime);
        var to = DateOnly.FromDateTime(Now.AddDays(7).DateTime);

        var coach = await f.Agenda(f.CoachUser).Handle(new(f.Squad.Id, from, to), default);

        // En orden: el partido ya jugado, el entrenamiento ya hecho y el partido que viene, cada uno con su tipo.
        Assert.Equal(
            [(SquadEventKind.Match, true), (SquadEventKind.Training, true), (SquadEventKind.Match, false)],
            coach.Select(i => (i.Kind, i.Done)));
        Assert.All(coach.Where(i => i.Kind == SquadEventKind.Match), i => Assert.Null(i.Training));
        Assert.NotNull(coach[1].Training);
        Assert.Equal((2, 1), (coach[0].Match!.HomeGoals, coach[0].Match!.AwayGoals));
        // El borrador de la convocatoria lo ve quien la prepara; el jugador, no.
        Assert.Equal(CallUpStatus.Draft, coach[2].CallUp!.Status);
        var player = await f.Agenda(f.PelayoUser).Handle(new(f.Squad.Id, from, to), default);
        Assert.Null(player.Single(i => i.Match?.Id == f.Upcoming.Id).CallUp);
    }

    [Fact]
    public async Task The_agenda_marks_the_played_match_whose_official_sheet_the_referee_has_not_closed()
    {
        var f = new TrainingFixture();
        var sheet = OfficialMatchSheet.Create(f.Played.Id, "test", "1", null, Now);
        OfficialSheetData Page(int? home, int? away) => new(null, "CD Vallobín", "Real Titánico", home, away,
            [new OfficialLineData(MatchSide.Home, 9, "CABAL GONZALEZ, IGNACIO", true, 0, null, 90, 0, 0, 0, 0, false)], []);
        sheet.Apply(Page(null, null), Now, closed: false);
        f.Sheets.Add(sheet);
        var from = DateOnly.FromDateTime(Now.AddDays(-7).DateTime);
        var to = DateOnly.FromDateTime(Now.AddDays(7).DateTime);
        async Task<bool?> Mark(Match match) =>
            (await f.Agenda(f.CoachUser).Handle(new(f.Squad.Id, from, to), default)).Single(i => i.Match?.Id == match.Id).Match!.OfficialSheetProvisional;

        Assert.True(await Mark(f.Played));
        Assert.False(await Mark(f.Upcoming));

        // En cuanto el árbitro la cierra, la marca se quita.
        sheet.Apply(Page(2, 1), Now.AddHours(6));
        Assert.False(await Mark(f.Played));
    }

    [Fact]
    public async Task The_agenda_shows_who_cannot_play_the_next_match()
    {
        var f = new TrainingFixture();
        f.Book(f.Pelayo, yellowCards: 0, redCard: true);
        f.Injure(f.Xuan, InjuryTypeCodes.AnkleSprain, null, Today.AddDays(-1), Today.AddDays(20));
        var from = DateOnly.FromDateTime(Now.AddDays(-7).DateTime);
        var to = DateOnly.FromDateTime(Now.AddDays(7).DateTime);

        var coach = await f.Agenda(f.CoachUser).Handle(new(f.Squad.Id, from, to), default);

        // Primero los sancionados y luego los lesionados, haya convocatoria o no; lo ya jugado no lleva la lista.
        Assert.Equal(
            [(f.Pelayo.Id, UnavailabilityKind.Suspended, "Roja directa en la jornada 1"), (f.Xuan.Id, UnavailabilityKind.Injured, "Lesionado: esguince de tobillo")],
            coach.Single(i => i.Match?.Id == f.Upcoming.Id).Unavailable!.Select(u => (u.SquadPlayerId, u.Kind, u.Reason)));
        Assert.Null(coach.Single(i => i.Match?.Id == f.Played.Id).Unavailable);
        // Un compañero ve que Xuan está lesionado, pero no de qué.
        var mate = await f.Agenda(f.PelayoUser).Handle(new(f.Squad.Id, from, to), default);
        Assert.Equal("Lesionado", mate.Single(i => i.Match?.Id == f.Upcoming.Id).Unavailable!.Single(u => u.Kind == UnavailabilityKind.Injured).Reason);
    }
}
