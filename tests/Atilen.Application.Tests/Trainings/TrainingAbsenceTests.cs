using Atilen.Application.Common;
using Atilen.Domain.Alerts;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Squads;
using Atilen.Domain.Trainings;
using static Atilen.Application.Tests.Trainings.TrainingFixture;

namespace Atilen.Application.Tests.Trainings;

// Las ausencias que avisa el jugador y lo que ve cada uno de las respuestas del entrenamiento.
public class TrainingAbsenceTests
{
    [Fact]
    public async Task A_player_warning_of_an_absence_alerts_the_staff_and_coming_after_all_clears_it()
    {
        var f = new TrainingFixture();
        var planned = await f.Plan().Handle(new(f.Squad.Id, TrainingKind.Season, null, Now.AddDays(1), 90, null, null, [], [], null), default);
        var session = Assert.Single(planned);

        var detail = await f.ReportAbsence(f.PelayoUser).Handle(new(session.Id, true, "Examen"), default);

        Assert.Equal((AttendanceStatus.WillMiss, "Examen"), (detail.Mine!.Status, detail.Mine.Reason));
        Assert.Equal((2, 1), (detail.Counts.Expected, detail.Counts.WillMiss));
        Assert.False(detail.CanEdit);
        var coachAlert = Assert.Single(f.Alerts, a => a.CoachId == f.Coach.Id);
        Assert.Single(f.Alerts, a => a.ClubId == f.Club.Id);
        Assert.Equal((AlertKind.TrainingAbsence, "Pelayo Fernández falta al entrenamiento"), (coachAlert.Kind, coachAlert.Title));
        Assert.Contains("de CD Vallobín. Motivo: Examen.", coachAlert.Message);
        Assert.Equal($"/plantillas/{f.Squad.Id}/agenda?sesion={session.Id}", coachAlert.Link);

        f.Clock.Advance(TimeSpan.FromMinutes(1));
        var back = await f.ReportAbsence(f.PelayoUser).Handle(new(session.Id, false, null), default);

        Assert.Equal(AttendanceStatus.Expected, back.Mine!.Status);
        Assert.All(f.Alerts.Where(a => a.Kind == AlertKind.TrainingAbsence), a => Assert.True(a.IsResolved));
    }

    [Fact]
    public async Task A_player_sees_only_his_own_line_and_a_summary_of_who_answered_who_goes_and_who_comes_on_trial()
    {
        var f = new TrainingFixture();
        var session = (await f.Plan().Handle(new(f.Squad.Id, TrainingKind.Season, null, Now.AddDays(1), 90, null, null, [], [], null), default)).Single().Id;
        await f.AddTrial().Handle(new(f.Squad.Id, session, null, "Iyán Cuervo", null), default);
        f.Injure(f.Xuan, InjuryTypeCodes.AnkleSprain, "Pisó mal", Today.AddDays(-2), Today.AddDays(19));

        // Nadie ha contestado todavía.
        var before = (await f.Get(f.PelayoUser).Handle(new(f.Squad.Id, session), default)).Counts;
        Assert.Equal((3, 0, 0, 1, 1), (before.Players, before.Answered, before.Confirmed, before.Injured, before.Trials));

        var going = await f.ReportAbsence(f.PelayoUser).Handle(new(session, false, null), default);
        Assert.Equal(Now, going.Mine!.RespondedAt);
        Assert.Equal(AttendanceStatus.Expected, going.Mine.Status);
        Assert.DoesNotContain(f.Alerts, a => a.Kind == AlertKind.TrainingAbsence);

        f.Clock.Advance(TimeSpan.FromMinutes(5));
        var nel = await f.ReportAbsence(f.NelUser).Handle(new(session, true, "Trabajo"), default);

        // Nel ve su línea y el resumen; ni la de Pelayo, ni la del lesionado, ni la del de prueba.
        Assert.Equal(f.Nel.Id, Assert.Single(nel.Attendance).SquadPlayerId);
        Assert.Same(nel.Mine, nel.Attendance.Single());
        Assert.False(nel.CanSupervise);
        Assert.Equal((3, 2, 1, 1, 1), (nel.Counts.Players, nel.Counts.Answered, nel.Counts.Confirmed, nel.Counts.Injured, nel.Counts.Trials));

        // El cuerpo técnico ve a todos, con quién contestó y cuándo.
        var staff = await f.Get(f.CoachUser).Handle(new(f.Squad.Id, session), default);
        Assert.Equal(4, staff.Attendance.Count);
        Assert.Equal(Now, staff.Attendance.Single(a => a.SquadPlayerId == f.Pelayo.Id).RespondedAt);
        Assert.Equal(("Trabajo", Now.AddMinutes(5)), (staff.Attendance.Single(a => a.SquadPlayerId == f.Nel.Id).Reason, staff.Attendance.Single(a => a.SquadPlayerId == f.Nel.Id).RespondedAt));
        Assert.Null(staff.Attendance.Single(a => a.Trial).RespondedAt);

        // Si el cuerpo técnico cambia lo que dijo, sigue constando que contestó, pero ya no que va.
        await f.SetAttendance().Handle(new(f.Squad.Id, session, [new(f.Pelayo.Id, null, AttendanceStatus.WillMiss, "Avisó en persona")]), default);
        var after = (await f.Get(f.PelayoUser).Handle(new(f.Squad.Id, session), default)).Counts;
        Assert.Equal((2, 0), (after.Answered, after.Confirmed));
    }

    [Fact]
    public async Task A_stranger_cannot_report_an_absence_nor_save_a_call_up()
    {
        var f = new TrainingFixture();
        var planned = await f.Plan().Handle(new(f.Squad.Id, TrainingKind.Season, null, Now.AddDays(1), 90, null, null, [], [], null), default);

        var absence = await Assert.ThrowsAsync<ForbiddenException>(() => f.ReportAbsence(f.StrangerUser).Handle(new(planned[0].Id, true, null), default));
        var callUp = await Assert.ThrowsAsync<ForbiddenException>(() => f.SaveCallUp(f.NelUser).Handle(new(f.Squad.Id, f.Upcoming.Id, [f.Pelayo.Id], null, null, null, null, true), default));

        Assert.Equal(ErrorCode.SquadPrivate, absence.Code);
        Assert.Equal(ErrorCode.SquadStaffOnly, callUp.Code);
        // Solo las citaciones a entrenar del Plan: ni ausencia ni convocatoria.
        Assert.All(f.Alerts, a => Assert.Equal(AlertKind.TrainingCall, a.Kind));
    }
}
