using Atilen.Application.Trainings;
using Atilen.Domain.Alerts;
using Atilen.Domain.Matches;
using Atilen.Domain.Trainings;
using static Atilen.Application.Tests.Trainings.TrainingFixture;

namespace Atilen.Application.Tests.Trainings;

// Los recordatorios de la próxima convocatoria al cuerpo técnico y al club.
public class CallUpReminderTests
{
    [Fact]
    public async Task The_call_up_that_is_due_is_the_next_match_one_and_it_moves_on_at_kickoff()
    {
        var f = new TrainingFixture();
        var later = Match.Schedule(f.Upcoming.SeasonId, 3, f.Team.Id, f.Rival.Id, Now.AddDays(10), "La Florida", null);
        f.ExtraMatches.Add(later);
        Task<MatchCallUpDto> CallUp(Match match) => f.GetCallUp(f.CoachUser).Handle(new(f.Squad.Id, match.Id), default);

        Assert.Equal((true, false), ((await CallUp(f.Upcoming)).IsNext, (await CallUp(later)).IsNext));
        var agenda = await f.Agenda(f.CoachUser).Handle(new(f.Squad.Id, DateOnly.FromDateTime(Now.AddDays(-7).DateTime), DateOnly.FromDateTime(Now.AddDays(14).DateTime)), default);
        Assert.Equal(
            [(f.Played.Id, false), (f.Upcoming.Id, true), (later.Id, false)],
            agenda.Where(i => i.Kind == SquadEventKind.Match).Select(i => (i.Match!.Id, i.IsNext)));

        // Al empezar el próximo, su convocatoria se cierra y la que toca preparar es la del siguiente.
        f.Clock.Advance(TimeSpan.FromDays(3) + TimeSpan.FromMinutes(1));
        var started = await CallUp(f.Upcoming);
        Assert.Equal((true, false), (started.Closed, started.IsNext));
        Assert.True((await CallUp(later)).IsNext);
    }

    [Fact]
    public async Task The_staff_and_the_club_are_reminded_of_the_next_call_up_the_day_before_until_it_is_sent()
    {
        var f = new TrainingFixture();
        List<Alert> DueAlerts() => f.Alerts.Where(a => a.Kind == AlertKind.CallUpDue).ToList();

        // A tres días del partido y a dos, todavía nada.
        Assert.Equal((0, 0, 0), Counts(await f.Reminders().Handle(new(), default)));
        f.Clock.Advance(TimeSpan.FromDays(1));
        Assert.Equal((0, 0, 0), Counts(await f.Reminders().Handle(new(), default)));

        // El día antes: uno para el entrenador y otro para el club, con el partido y su día.
        f.Clock.Advance(TimeSpan.FromDays(1));
        Assert.Equal((1, 2, 0), Counts(await f.Reminders().Handle(new(), default)));
        Assert.Equal([f.Coach.Id], DueAlerts().Select(a => a.CoachId).OfType<Guid>());
        Assert.Equal([f.Club.Id], DueAlerts().Select(a => a.ClubId).OfType<Guid>());
        var first = DueAlerts()[0];
        Assert.Equal("Convocatoria por hacer: CD Vallobín - Real Titánico", first.Title);
        Assert.Equal($"/plantillas/{f.Squad.Id}/partidos/{f.Upcoming.Id}?tab=convocatoria", first.Link);
        Assert.Equal(CallUps.DayOf(f.Upcoming.KickoffAt), first.DueOn);

        // No se repite en cada pasada, y un borrador no cuenta como enviada.
        Assert.Equal((0, 0, 0), Counts(await f.Reminders().Handle(new(), default)));
        await f.SaveCallUp().Handle(new(f.Squad.Id, f.Upcoming.Id, [f.Pelayo.Id], null, null, null, null, Publish: false), default);
        Assert.Equal((0, 0, 0), Counts(await f.Reminders().Handle(new(), default)));
        Assert.Equal(2, DueAlerts().Count(a => !a.IsResolved));

        // Al enviarla se resuelven en el momento, y la pasada siguiente no vuelve a avisar.
        await f.SaveCallUp().Handle(new(f.Squad.Id, f.Upcoming.Id, [f.Pelayo.Id, f.Nel.Id], null, null, null, null, Publish: true), default);
        Assert.All(DueAlerts(), a => Assert.True(a.IsResolved));
        Assert.Equal((0, 0, 0), Counts(await f.Reminders().Handle(new(), default)));
    }

    [Fact]
    public async Task A_reminder_left_unanswered_is_resolved_at_kickoff_and_the_next_match_gets_its_own_the_day_before()
    {
        var f = new TrainingFixture();
        var later = Match.Schedule(f.Upcoming.SeasonId, 3, f.Team.Id, f.Rival.Id, Now.AddDays(10), "La Florida", null);
        f.ExtraMatches.Add(later);

        f.Clock.Advance(TimeSpan.FromDays(2));
        Assert.Equal((1, 2, 0), Counts(await f.Reminders().Handle(new(), default)));

        // Empieza sin convocatoria: ya no se puede hacer y su aviso se resuelve. El siguiente queda a una semana: aún nada.
        f.Clock.Advance(TimeSpan.FromDays(1) + TimeSpan.FromMinutes(1));
        Assert.Equal((0, 0, 2), Counts(await f.Reminders().Handle(new(), default)));

        // El día antes del siguiente, el suyo, que dice que se quedó en borrador.
        await f.SaveCallUp().Handle(new(f.Squad.Id, later.Id, [f.Pelayo.Id], null, null, null, null, Publish: false), default);
        f.Clock.Advance(TimeSpan.FromDays(6));
        Assert.Equal((1, 2, 0), Counts(await f.Reminders().Handle(new(), default)));
        var open = f.Alerts.Where(a => a.Kind == AlertKind.CallUpDue && !a.IsResolved).ToList();
        Assert.Equal(2, open.Count);
        Assert.All(open, a => Assert.Contains(later.Id.ToString("N"), a.Key));
        Assert.All(open, a => Assert.StartsWith("Convocatoria en borrador", a.Title));
    }

    private static (int CallUps, int Raised, int Resolved) Counts(CallUpRemindersSynced result) => (result.CallUps, result.Raised, result.Resolved);
}
