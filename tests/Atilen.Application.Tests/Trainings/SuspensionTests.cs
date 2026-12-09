using Atilen.Domain.Alerts;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Matches;
using Atilen.Domain.OfficialSheets;
using Atilen.Domain.Performances;
using Atilen.Domain.Sanctions;
using Atilen.Domain.Squads;
using Atilen.Domain.Trainings;
using static Atilen.Application.Tests.Trainings.TrainingFixture;

namespace Atilen.Application.Tests.Trainings;

// Las sanciones (tarjetas del acta y resoluciones del comité) y los avisos de suspensión.
public class SuspensionTests
{
    [Fact]
    public async Task A_player_sent_off_in_the_last_match_is_suspended_for_the_next_and_cannot_go_called_up()
    {
        var f = new TrainingFixture();
        f.Book(f.Pelayo, yellowCards: 0, redCard: true);

        var error = await Assert.ThrowsAsync<DomainException>(() =>
            f.SaveCallUp().Handle(new(f.Squad.Id, f.Upcoming.Id, [f.Pelayo.Id, f.Nel.Id], null, null, null, null, Publish: false), default));
        Assert.Equal(ErrorCode.CallUpPlayerSuspended, error.Code);
        Assert.Equal(["Pelayo Fernández", "roja directa en la jornada 1"], error.Args.OfType<string>());

        var saved = await f.SaveCallUp().Handle(new(f.Squad.Id, f.Upcoming.Id, [f.Nel.Id], null, null, null, null, Publish: true), default);
        var pelayo = saved.Entries.Single(e => e.SquadPlayerId == f.Pelayo.Id);
        Assert.Equal((false, true, SuspensionCause.RedCard, "Roja directa en la jornada 1"), (pelayo.Called, pelayo.Suspended, pelayo.Suspension!.Cause, pelayo.Suspension.Reason));
        Assert.False(saved.Entries.Single(e => e.SquadPlayerId == f.Nel.Id).Suspended);

        // La sanción la publica la federación: la ve el propio jugador en su convocatoria, en «Agenda › Mis convocatorias» y al firmar.
        Assert.True((await f.GetCallUp(f.PelayoUser).Handle(new(f.Squad.Id, f.Upcoming.Id), default)).Mine!.Suspended);
        Assert.True((await f.MyCallUps(f.PelayoUser).Handle(new(), default)).Single().Mine.Suspended);
        var answered = await f.Respond(f.PelayoUser).Handle(new(saved.Id!.Value, CallUpResponse.Acknowledged), default);
        Assert.Equal("Roja directa en la jornada 1", answered.Mine.Suspension?.Reason);
    }

    [Fact]
    public async Task The_closed_official_sheet_has_the_last_word_on_the_cards()
    {
        var f = new TrainingFixture();
        // En el acta interna se le apuntó la roja a Pelayo; la de la federación, ya cerrada, se la pone a Nel.
        f.Book(f.Pelayo, yellowCards: 0, redCard: true);
        f.CloseOfficialSheet(
            new OfficialLineData(MatchSide.Home, 9, "FERNANDEZ, PELAYO", true, null, null, 90, 0, 0, 0, 1, false),
            new OfficialLineData(MatchSide.Home, 1, "SUAREZ, NEL", true, null, null, 90, 0, 0, 0, 0, true));

        var saved = await f.SaveCallUp().Handle(new(f.Squad.Id, f.Upcoming.Id, [f.Pelayo.Id], null, null, null, null, Publish: false), default);

        Assert.Equal(
            [(f.Nel.Id, true, 0), (f.Pelayo.Id, false, 1), (f.Xuan.Id, false, 0)],
            saved.Entries.OrderBy(e => e.PlayerName).Select(e => (e.SquadPlayerId, e.Suspended, e.CycleYellows)));
    }

    [Fact]
    public async Task With_four_yellows_in_the_cycle_a_player_arrives_warned_to_the_call_up()
    {
        var f = new TrainingFixture();
        f.Book(f.Pelayo, yellowCards: 1, redCard: false);
        // Tres partidos más ya jugados antes del próximo (adelantados de otras jornadas), con una amarilla en cada uno.
        foreach (var (matchday, daysAgo) in new[] { (3, 3), (4, 2), (5, 1) })
        {
            var played = Match.Schedule(f.Upcoming.SeasonId, matchday, f.Team.Id, f.Rival.Id, Now.AddDays(-daysAgo), "La Florida", null);
            played.RecordResult(1, 0, Now.AddDays(-daysAgo).AddHours(2));
            f.ExtraMatches.Add(played);
            f.Performances.Add(PlayerMatchPerformance.Record(f.Squad, f.Pelayo, played, SquadEditor.Coach(f.Coach.Id),
                new PerformanceStats(true, 90, 0, 0, 0, 0, 0, 0, 0, 0, 1, false, null), Now));
        }

        var callUp = await f.GetCallUp(f.CoachUser).Handle(new(f.Squad.Id, f.Upcoming.Id), default);

        var pelayo = callUp.Entries.Single(e => e.SquadPlayerId == f.Pelayo.Id);
        Assert.Equal((4, true, false), (pelayo.CycleYellows, pelayo.Warned, pelayo.Suspended));
        Assert.DoesNotContain(callUp.Entries, e => e.SquadPlayerId != f.Pelayo.Id && e.Warned);
        // El propio jugador lo ve igual en su convocatoria.
        Assert.True((await f.GetCallUp(f.PelayoUser).Handle(new(f.Squad.Id, f.Upcoming.Id), default)).Mine!.Warned);
    }

    [Fact]
    public async Task The_committee_decides_how_many_matches_a_sending_off_costs()
    {
        var f = new TrainingFixture();
        f.CloseOfficialSheet(new OfficialLineData(MatchSide.Home, 9, "FERNANDEZ, PELAYO", true, null, null, 60, 0, 0, 0, 0, true));
        var third = Match.Schedule(f.Upcoming.SeasonId, 3, f.Rival.Id, f.Team.Id, Now.AddDays(10), "La Pixarra", null);
        var fourth = Match.Schedule(f.Upcoming.SeasonId, 4, f.Team.Id, f.Rival.Id, Now.AddDays(17), "La Florida", null);
        f.ExtraMatches.AddRange([third, fourth]);
        f.Sanction("FERNANDEZ, PELAYO", 3);

        var saved = await f.SaveCallUp().Handle(new(f.Squad.Id, f.Upcoming.Id, [f.Nel.Id], null, null, null, null, Publish: false), default);

        var pelayo = saved.Entries.Single(e => e.SquadPlayerId == f.Pelayo.Id).Suspension!;
        Assert.Equal((SuspensionCause.Committee, "Sanción del comité por la jornada 1: agredir a otro (1.º de 3 partidos)", 3, 1),
            (pelayo.Cause, pelayo.Reason, pelayo.Matches, pelayo.Nth));
        // El tercero de los tres partidos, en la jornada 4.
        Assert.Equal(3, (await f.GetCallUp(f.CoachUser).Handle(new(f.Squad.Id, fourth.Id), default)).Entries.Single(e => e.SquadPlayerId == f.Pelayo.Id).Suspension!.Nth);
    }

    [Fact]
    public async Task What_the_committee_puts_to_a_rival_with_the_same_name_is_not_ours()
    {
        var f = new TrainingFixture();
        f.CloseOfficialSheet(new OfficialLineData(MatchSide.Home, 9, "FERNANDEZ, PELAYO", true, null, null, 60, 0, 0, 0, 0, true));
        f.Sanction("FERNANDEZ, PELAYO", 4, team: "Real Titánico");

        var saved = await f.SaveCallUp().Handle(new(f.Squad.Id, f.Upcoming.Id, [f.Nel.Id], null, null, null, null, Publish: false), default);

        // A Pelayo le sigue contando su roja: el mínimo, un partido.
        Assert.Equal(SuspensionCause.RedCard, saved.Entries.Single(e => e.SquadPlayerId == f.Pelayo.Id).Suspension!.Cause);
    }

    [Fact]
    public async Task A_committee_suspension_reaches_the_player_his_staff_and_his_club_once()
    {
        var f = new TrainingFixture();
        f.CloseOfficialSheet(new OfficialLineData(MatchSide.Home, 9, "FERNANDEZ, PELAYO", true, null, null, 60, 0, 0, 0, 0, true));
        f.ExtraMatches.Add(Match.Schedule(f.Upcoming.SeasonId, 3, f.Rival.Id, f.Team.Id, Now.AddDays(10), "La Pixarra", null));
        var resolution = f.Sanction("FERNANDEZ, PELAYO", 3);

        var first = await f.SuspensionAlerts().Handle(new(), default);

        Assert.Equal((1, 0), (first.Raised, first.Resolved));
        var mine = Assert.Single(f.PlayerAlerts);
        Assert.Equal((f.PelayoAccount.Id, AlertKind.LeagueSuspension, "Te han caído 3 partidos de suspensión"), (mine.PlayerId!.Value, mine.Kind, mine.Title));
        Assert.Equal(
            "El comité de competición te ha sancionado por la jornada 1 (CD Vallobín - Real Titánico): agredir a otro. " +
            "No puedes jugar contra Real Titánico (19/10) ni contra Real Titánico (26/10).",
            mine.Message);
        Assert.Contains(f.Alerts, a => a.CoachId == f.Coach.Id && a.Title == "Pelayo Fernández: 3 partidos de suspensión");
        Assert.Contains(f.Alerts, a => a.ClubId == f.Club.Id && a.Title == "Pelayo Fernández: 3 partidos de suspensión");

        // Una vez por sanción.
        Assert.Equal(0, (await f.SuspensionAlerts().Handle(new(), default)).Raised);

        // Recurso estimado: se queda en uno. Aviso nuevo y los del anterior, resueltos.
        resolution.Apply(null, [new CommitteeSanctionData("CD Vallobín", "FERNANDEZ, PELAYO", "105", "Agredir a otro", 1)], Now);
        var appeal = await f.SuspensionAlerts().Handle(new(), default);
        Assert.Equal((1, 3), (appeal.Raised, appeal.Resolved));
        Assert.Equal("Te ha caído 1 partido de suspensión", Assert.Single(f.PlayerAlerts, a => !a.IsResolved).Title);

        // Cumplida: ya no queda nada abierto.
        f.Clock.Advance(TimeSpan.FromDays(4));
        var served = await f.SuspensionAlerts().Handle(new(), default);
        Assert.Equal((0, 3), (served.Raised, served.Resolved));
        Assert.All(f.Alerts.Where(a => a.Kind == AlertKind.LeagueSuspension), a => Assert.True(a.IsResolved));
    }
}
