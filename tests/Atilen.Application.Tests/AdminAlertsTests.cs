using Atilen.Application.Admin.Alerts;
using Atilen.Application.Jobs;
using Atilen.Infrastructure.Alerts;
using Atilen.Infrastructure.RealData;
using Microsoft.EntityFrameworkCore;

namespace Atilen.Application.Tests;

// Los avisos por correo al administrador: el primero de cada cosa en el momento, después uno al día como mucho, y lo
// que vuelve a ir bien los rearma. Lo avisado se apunta en la base del entorno, también dentro de una descarga.
public class AdminAlertsTests(JobSqlFixture fixture) : IClassFixture<JobSqlFixture>
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 9, 0, 0, TimeSpan.Zero);

    private static Abstractions.Alerts.AdminAlert Failed(string error = "sin red") =>
        AdminAlertCatalog.JobFailed(JobNames.FootballData, "Datos de las ligas", JobRunStatus.Failed, [error]);

    [LocalSqlFact]
    public async Task The_first_failure_mails_at_once_and_then_once_a_day_while_it_keeps_failing()
    {
        await fixture.Reset();
        var outbox = new FakeOutbox();
        var clock = new FakeTimeProvider(Now);
        var alerts = fixture.Alerts(outbox, clock);

        await alerts.RaiseAsync(Failed(), default);
        clock.Advance(TimeSpan.FromHours(23));
        await alerts.RaiseAsync(Failed(), default);
        clock.Advance(TimeSpan.FromHours(2));
        await alerts.RaiseAsync(Failed("sigue sin red"), default);

        Assert.Equal(2, outbox.Sent.Count);
        var mail = outbox.Sent[0];
        Assert.Equal(("diego@atilen.test", "Atilen: ha fallado «Datos de las ligas»"), (mail.To, mail.Subject));
        Assert.Contains("- sin red", mail.Text);
        Assert.Contains("https://atilen.test/jobs", mail.Text);
        Assert.Contains("sigue sin red", outbox.Sent[1].Text);
    }

    [LocalSqlFact]
    public async Task What_works_again_rearms_the_alert_and_each_key_goes_on_its_own()
    {
        await fixture.Reset();
        var outbox = new FakeOutbox();
        var alerts = fixture.Alerts(outbox, new FakeTimeProvider(Now));

        await alerts.RaiseAsync(Failed(), default);
        await alerts.RaiseAsync(AdminAlertCatalog.JobFailed(JobNames.Backup, "Copia de seguridad", JobRunStatus.Failed, ["disco lleno"]), default);
        await alerts.ResolveAsync(AdminAlertCatalog.JobKey(JobNames.FootballData), default);
        await alerts.RaiseAsync(Failed(), default);

        Assert.Equal(
            ["Atilen: ha fallado «Datos de las ligas»", "Atilen: la copia de seguridad ha fallado", "Atilen: ha fallado «Datos de las ligas»"],
            outbox.Sent.Select(m => m.Subject));
    }

    [LocalSqlFact]
    public async Task Inside_a_real_data_download_the_alert_is_kept_in_the_environment_database()
    {
        await fixture.Reset();
        var alerts = fixture.Alerts(new FakeOutbox(), new FakeTimeProvider(Now));

        using (RealDataAmbient.Enter()) await alerts.RaiseAsync(Failed(), default);

        await using var db = fixture.Db();
        Assert.Equal("job:football-data", (await db.Set<AdminAlertState>().SingleAsync()).Key);
    }

    [LocalSqlFact]
    public async Task Without_an_address_or_without_mail_nothing_is_sent_nor_kept()
    {
        await fixture.Reset();
        var withoutAddress = new FakeOutbox();
        await fixture.Alerts(withoutAddress, new FakeTimeProvider(Now), email: "").RaiseAsync(Failed(), default);
        await fixture.Alerts(new FakeOutbox(available: false), new FakeTimeProvider(Now)).RaiseAsync(Failed(), default);

        Assert.Empty(withoutAddress.Sent);
        await using var db = fixture.Db();
        Assert.False(await db.Set<AdminAlertState>().AnyAsync());
    }

    [Fact]
    public void A_wrongly_written_address_does_not_start()
    {
        var validator = new AdminAlertOptionsValidator();

        Assert.True(validator.Validate(null, new AdminAlertOptions { Email = "" }).Succeeded);
        Assert.True(validator.Validate(null, new AdminAlertOptions { Email = "diego@atilen.com" }).Succeeded);
        Assert.True(validator.Validate(null, new AdminAlertOptions { Email = "diego" }).Failed);
    }
}
