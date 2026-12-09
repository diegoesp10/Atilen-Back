using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Players;
using Atilen.Domain.Trainings;
using static Atilen.Application.Tests.Trainings.TrainingFixture;

namespace Atilen.Application.Tests.Trainings;

// Los jugadores que vienen a prueba a un entrenamiento.
public class TrialPlayerTests
{
    [Fact]
    public async Task A_trial_player_joins_a_session_by_name_and_is_reused_by_that_name()
    {
        var f = new TrainingFixture();
        var planned = await f.Plan().Handle(new(f.Squad.Id, TrainingKind.Season, null, Now.AddDays(1), 90, null, null, [], [DayOfWeek.Saturday, DayOfWeek.Sunday], DateOnly.FromDateTime(Now.AddDays(8).DateTime)), default);
        var first = planned[0].Id;
        var second = planned[1].Id;

        var detail = await f.AddTrial().Handle(new(f.Squad.Id, first, null, "  Iyán Cuervo ", "Viene del Llanera"), default);
        await f.AddTrial().Handle(new(f.Squad.Id, second, null, "iyan cuervo", null), default);

        var trial = Assert.Single(f.Trials);
        Assert.Equal(("Iyán Cuervo", "Viene del Llanera", false), (trial.FullName, trial.Notes, trial.IsPromoted));
        var line = Assert.Single(detail.Attendance, a => a.Trial);
        Assert.Equal((trial.Id, "Iyán Cuervo", AttendanceStatus.Expected), (line.TrialPlayerId, line.PlayerName, line.Status));
        // Tres de la plantilla más el de prueba.
        Assert.Equal(4, detail.Counts.Expected);
        Assert.All(f.Trainings.Take(2), s => Assert.NotNull(s.TrialAttendanceOf(trial.Id)));

        // El jugador de la plantilla no lo ve en la lista (solo ve la suya), pero sí cuántos vienen a prueba.
        var seen = await f.ReportAbsence(f.PelayoUser).Handle(new(first, false, null), default);
        Assert.DoesNotContain(seen.Attendance, a => a.Trial);
        Assert.Equal(1, seen.Counts.Trials);
    }

    [Fact]
    public async Task Promoting_a_trial_player_adds_him_to_the_squad_and_keeps_his_attendance()
    {
        var f = new TrainingFixture();
        var planned = await f.Plan().Handle(new(f.Squad.Id, TrainingKind.Season, null, Now.AddDays(1), 90, null, null, [], [], null), default);
        var session = planned[0].Id;
        await f.AddTrial().Handle(new(f.Squad.Id, session, null, "Iyán Cuervo", null), default);
        var trial = f.Trials.Single();
        await f.SetAttendance().Handle(new(f.Squad.Id, session, [new(null, trial.Id, AttendanceStatus.Attended, null)]), default);

        var card = await f.Promote().Handle(new(f.Squad.Id, trial.Id, Position.Midfielder, 14), default);

        Assert.Equal(("Iyán Cuervo", Position.Midfielder, 14), (card.FullName, card.Position, card.ShirtNumber));
        Assert.Contains(f.Squad.ActivePlayers, p => p.Id == card.Id);
        Assert.Equal((card.Id, Now), (trial.PromotedSquadPlayerId, trial.PromotedAt));
        var line = f.Trainings.Single().AttendanceOf(card.Id);
        Assert.NotNull(line);
        Assert.Equal((AttendanceStatus.Attended, (Guid?)null), (line.Status, line.TrialPlayerId));
        Assert.Null(f.Trainings.Single().TrialAttendanceOf(trial.Id));

        var again = await Assert.ThrowsAsync<DomainException>(() => f.Promote().Handle(new(f.Squad.Id, trial.Id, Position.Midfielder, null), default));
        Assert.Equal(ErrorCode.TrialPlayerPromoted, again.Code);
    }
}
