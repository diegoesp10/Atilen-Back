using Atilen.Application.Trainings;
using Atilen.Domain.Alerts;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Trainings;
using static Atilen.Application.Tests.Trainings.TrainingFixture;

namespace Atilen.Application.Tests.Trainings;

// Las series de entrenamientos y sus sesiones: planificarlas, moverlas, cancelarlas y borrarlas.
public class TrainingSeriesTests
{
    [Fact]
    public async Task A_weekly_plan_creates_one_session_per_date_sharing_the_series_and_the_exercises()
    {
        var f = new TrainingFixture();
        // Lunes 19 de octubre de 2026 a las 18:00 UTC; lunes y miércoles hasta el viernes 30.
        var first = new DateTimeOffset(2026, 10, 19, 18, 0, 0, TimeSpan.Zero);
        var items = new List<TrainingItemInput> { new(null, "Calentamiento", ExerciseType.Warmup, 15, null), new(null, "Rondo", ExerciseType.Technical, 20, null) };

        var created = await f.Plan().Handle(new(f.Squad.Id, TrainingKind.Season, null, first, 90, "La Florida", null, items, [DayOfWeek.Monday, DayOfWeek.Wednesday], new DateOnly(2026, 10, 30)), default);

        Assert.Equal(4, created.Count);
        Assert.Equal(4, f.Trainings.Count);
        var seriesId = Assert.Single(f.Trainings.Select(s => s.SeriesId).Distinct());
        Assert.NotNull(seriesId);
        Assert.All(f.Trainings, s => Assert.Equal(35, s.PlannedMinutes));
        Assert.All(created, s => Assert.Equal((3, 2, "Entrenamiento de la semana"), (s.Counts.Expected, s.ItemsCount, s.Title)));
        Assert.Equal(1, f.Saves);

        var single = await f.Plan().Handle(new(f.Squad.Id, TrainingKind.Recovery, "Suave", first.AddDays(7), 60, null, null, [], [], null), default);
        Assert.Null(Assert.Single(single).SeriesId);
    }

    [Fact]
    public async Task Planning_a_series_cites_each_player_with_an_account_once()
    {
        var f = new TrainingFixture();

        await f.Plan().Handle(new(f.Squad.Id, TrainingKind.Season, null, Now.AddDays(1), 90, "La Florida", null, [], [DayOfWeek.Monday, DayOfWeek.Wednesday], DateOnly.FromDateTime(Now.AddDays(20).DateTime)), default);

        // Una citación por jugador con cuenta para toda la serie (Xuan no tiene cuenta); no es una convocatoria.
        Assert.True(f.Trainings.Count > 2);
        Assert.Equal(2, f.Alerts.Count);
        Assert.All(f.Alerts, a => Assert.Equal(AlertKind.TrainingCall, a.Kind));
        var pelayo = Assert.Single(f.Alerts, a => a.PlayerId == f.PelayoAccount.Id);
        Assert.Equal($"Te citan a entrenar: {f.Trainings.Count} sesiones", pelayo.Title);
        Assert.Contains("lunes y miércoles", pelayo.Message);
        Assert.Contains("La Florida", pelayo.Message);
        Assert.StartsWith($"/plantillas/{f.Squad.Id}/agenda", pelayo.Link);
    }

    [Fact]
    public async Task Moving_or_cancelling_a_session_tells_the_players_again()
    {
        var f = new TrainingFixture();
        var planned = await f.Plan().Handle(new(f.Squad.Id, TrainingKind.Season, null, Now.AddDays(1), 90, null, null, [], [], null), default);
        var id = planned.Single().Id;

        // Cambiar solo las notas no avisa; moverla de hora, sí, y resuelve la citación anterior.
        await f.Update().Handle(new(f.Squad.Id, id, TrainingKind.Season, null, Now.AddDays(1), 90, null, "Traed peto"), default);
        Assert.Equal(2, f.Alerts.Count);
        f.Clock.Advance(TimeSpan.FromMinutes(1));
        await f.Update().Handle(new(f.Squad.Id, id, TrainingKind.Season, null, Now.AddDays(1).AddHours(1), 90, null, "Traed peto"), default);
        var pelayo = f.Alerts.Where(a => a.PlayerId == f.PelayoAccount.Id).OrderBy(a => a.CreatedAt).ToList();
        Assert.Equal([true, false], pelayo.Select(a => a.IsResolved));
        Assert.StartsWith("Entrenamiento cambiado", pelayo[1].Title);

        f.Clock.Advance(TimeSpan.FromMinutes(1));
        await f.Delete().Handle(new(f.Squad.Id, id), default);
        pelayo = f.Alerts.Where(a => a.PlayerId == f.PelayoAccount.Id).OrderBy(a => a.CreatedAt).ToList();
        Assert.Equal([true, true, false], pelayo.Select(a => a.IsResolved));
        Assert.StartsWith("Entrenamiento anulado", pelayo[2].Title);
        Assert.All(f.Alerts, a => Assert.Equal(AlertKind.TrainingCall, a.Kind));
    }

    [Fact]
    public async Task A_finished_session_cannot_be_deleted_and_a_series_goes_one_session_at_a_time()
    {
        var f = new TrainingFixture();
        // Lunes 19 y miércoles 21, 26 y 28 de octubre a las 18:00 UTC.
        var first = new DateTimeOffset(2026, 10, 19, 18, 0, 0, TimeSpan.Zero);
        var planned = await f.Plan().Handle(new(f.Squad.Id, TrainingKind.Season, null, first, 90, null, null, [], [DayOfWeek.Monday, DayOfWeek.Wednesday], new DateOnly(2026, 10, 30)), default);
        var (monday, wednesday) = (planned[0].Id, planned[1].Id);

        await f.Delete().Handle(new(f.Squad.Id, wednesday), default);
        f.Clock.Advance(TimeSpan.FromDays(4));
        var locked = await Assert.ThrowsAsync<DomainException>(() => f.Delete().Handle(new(f.Squad.Id, monday), default));

        Assert.Equal(ErrorCode.TrainingPastLocked, locked.Code);
        Assert.Equal(3, f.Trainings.Count);
        Assert.Contains(f.Trainings, s => s.Id == monday);
        Assert.DoesNotContain(f.Trainings, s => s.Id == wednesday);
    }
}
