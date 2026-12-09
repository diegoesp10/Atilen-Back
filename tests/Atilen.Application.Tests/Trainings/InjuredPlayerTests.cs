using Atilen.Domain.Alerts;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Squads;
using Atilen.Domain.Trainings;
using static Atilen.Application.Tests.Trainings.TrainingFixture;

namespace Atilen.Application.Tests.Trainings;

// Los jugadores lesionados en los entrenamientos y en la convocatoria.
public class InjuredPlayerTests
{
    [Fact]
    public async Task An_injured_player_does_not_train_the_staff_sees_why_and_teammates_only_how_many_are_out()
    {
        var f = new TrainingFixture();
        var session = (await f.Plan().Handle(new(f.Squad.Id, TrainingKind.Season, null, Now.AddDays(1), 90, null, null, [], [], null), default)).Single().Id;
        var injury = f.Injure(f.Pelayo, InjuryTypeCodes.AnkleSprain, "Pisó mal en el partido", Today.AddDays(-2), Today.AddDays(19));

        var staff = await f.Get(f.CoachUser).Handle(new(f.Squad.Id, session), default);
        var line = staff.Attendance.Single(a => a.SquadPlayerId == f.Pelayo.Id);
        Assert.True(line.Injured);
        Assert.Equal(("Esguince de tobillo", "Pisó mal en el partido", Today.AddDays(19)), (line.Injury!.TypeLabel, line.Injury.Reason, line.Injury.ExpectedReturnOn));
        // No cuenta como esperado, ni vino ni faltó.
        Assert.Equal((2, 1), (staff.Counts.Expected, staff.Counts.Injured));

        // Es un dato de salud: el compañero no ve su línea, solo cuántos están lesionados; el propio jugador ve la suya.
        var teammate = await f.Get(f.NelUser).Handle(new(f.Squad.Id, session), default);
        Assert.DoesNotContain(teammate.Attendance, a => a.SquadPlayerId == f.Pelayo.Id);
        Assert.Equal(1, teammate.Counts.Injured);
        Assert.NotNull((await f.Get(f.PelayoUser).Handle(new(f.Squad.Id, session), default)).Mine!.Injury);

        var marked = await Assert.ThrowsAsync<DomainException>(() =>
            f.SetAttendance().Handle(new(f.Squad.Id, session, [new(f.Pelayo.Id, null, AttendanceStatus.WillMiss, null)]), default));
        var warned = await Assert.ThrowsAsync<DomainException>(() => f.ReportAbsence(f.PelayoUser).Handle(new(session, true, null), default));
        Assert.Equal((ErrorCode.TrainingPlayerInjured, ErrorCode.TrainingPlayerInjured), (marked.Code, warned.Code));
        Assert.DoesNotContain(f.Alerts, a => a.Kind == AlertKind.TrainingAbsence);

        // Con el alta antes de la sesión, vuelve a entrenar.
        injury.Close(Today.AddDays(1), Now);
        var back = await f.Get(f.CoachUser).Handle(new(f.Squad.Id, session), default);
        Assert.False(back.Attendance.Single(a => a.SquadPlayerId == f.Pelayo.Id).Injured);
        Assert.Equal((3, 0), (back.Counts.Expected, back.Counts.Injured));
    }

    [Fact]
    public async Task An_injured_player_cannot_go_called_up_and_the_staff_sees_his_injury_in_the_list()
    {
        var f = new TrainingFixture();
        f.Injure(f.Nel, InjuryTypeCodes.MuscleTear, null, Today.AddDays(-1));

        var error = await Assert.ThrowsAsync<DomainException>(() =>
            f.SaveCallUp().Handle(new(f.Squad.Id, f.Upcoming.Id, [f.Pelayo.Id, f.Nel.Id], null, null, null, null, Publish: false), default));
        Assert.Equal(ErrorCode.CallUpPlayerInjured, error.Code);
        Assert.Contains("Nel Suárez", error.Args.OfType<string>());

        var saved = await f.SaveCallUp().Handle(new(f.Squad.Id, f.Upcoming.Id, [f.Pelayo.Id], null, null, null, null, Publish: true), default);
        var nel = saved.Entries.Single(e => e.SquadPlayerId == f.Nel.Id);
        Assert.Equal((false, true, "Rotura fibrilar"), (nel.Called, nel.Injured, nel.Injury!.TypeLabel));

        // Al jugador le llega su convocatoria con su lesión; a un compañero, sin el detalle.
        var own = await f.GetCallUp(f.NelUser).Handle(new(f.Squad.Id, f.Upcoming.Id), default);
        var mate = await f.GetCallUp(f.PelayoUser).Handle(new(f.Squad.Id, f.Upcoming.Id), default);
        Assert.NotNull(own.Mine!.Injury);
        Assert.Equal((true, null), (mate.Entries.Single(e => e.SquadPlayerId == f.Nel.Id).Injured, mate.Entries.Single(e => e.SquadPlayerId == f.Nel.Id).Injury));
        // Al darse por enterado también ve por qué no va.
        var answered = await f.Respond(f.NelUser).Handle(new(saved.Id!.Value, CallUpResponse.Acknowledged), default);
        Assert.Equal((true, "Rotura fibrilar"), (answered.Mine.Injured, answered.Mine.Injury?.TypeLabel));
    }
}
