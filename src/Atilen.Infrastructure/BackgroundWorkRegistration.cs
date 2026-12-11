using Atilen.Infrastructure.Email;
using Atilen.Infrastructure.FootballData;
using Atilen.Infrastructure.Licensing;
using Atilen.Infrastructure.RealData;
using Microsoft.Extensions.DependencyInjection;

namespace Atilen.Infrastructure;

internal static class BackgroundWorkRegistration
{
    public static void AddBackgroundWork(this IServiceCollection services)
    {
        // Datos reales: un solo entorno descarga a la vez (RealDataLease) y todos copian la base compartida a la suya.
        services.AddHostedService(sp => sp.GetRequiredService<RealDataLease>());
        services.AddHostedService<RealDataCopyWorker>();

        services.AddHostedService<FootballDataSyncWorker>();

        // Actas oficiales: el proceso que las descarga y guarda, y el que encola las del fin de semana.
        services.AddHostedService<Atilen.Infrastructure.OfficialSheets.OfficialSheetSyncWorker>();
        services.AddHostedService<Atilen.Infrastructure.OfficialSheets.WeeklySheetQueueWorker>();

        services.AddHostedService<LicenseRenewalWorker>();
        services.AddHostedService<Atilen.Infrastructure.Alerts.LicenseAlertsWorker>();
        // Los avisos nuevos de la campanita, como notificaciones push a los dispositivos de su destinatario.
        Push.PushRegistration.AddPushWorker(services);
        services.AddHostedService<Atilen.Infrastructure.Squads.InjuryCarryOverWorker>();
        services.AddHostedService<Atilen.Infrastructure.Referees.MatchOfficialsWorker>();
        services.AddHostedService<Atilen.Infrastructure.Sanctions.CommitteeSanctionsWorker>();
        services.AddHostedService<Atilen.Infrastructure.Sanctions.SuspensionAlertsWorker>();
        services.AddHostedService<Atilen.Infrastructure.OfficialSheets.OfficialSheetAlertsWorker>();
        services.AddHostedService<Atilen.Infrastructure.MatchReports.MatchReportsWorker>();
        services.AddHostedService<Atilen.Infrastructure.MatchReports.InjuryProposalsWorker>();
        services.AddHostedService<Atilen.Infrastructure.Alerts.CallUpRemindersWorker>();
        services.AddHostedService<Atilen.Infrastructure.Alerts.MatchReschedulesWorker>();
        services.AddHostedService<Atilen.Infrastructure.Stats.PreviewAccuracyWorker>();
        services.AddHostedService<Atilen.Infrastructure.Passes.PassPayoutsWorker>();
        services.AddHostedService<Atilen.Infrastructure.FootballData.LeagueZonesWorker>();
        services.AddHostedService<Atilen.Infrastructure.Grounds.GroundsWorker>();
        services.AddHostedService<Atilen.Infrastructure.Privacy.DataRetentionWorker>();

        // Cola de avisos de la pasarela (webhooks de Stripe o eventos de la simulada) y el proceso que los aplica.
        services.AddHostedService<PaymentEventWorker>();

        // Los correos encolados (enlace de la contraseña nueva, aviso de que ha cambiado) salen por aquí.
        services.AddHostedService<EmailOutboxWorker>();
    }
}
