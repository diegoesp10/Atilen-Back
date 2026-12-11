using Atilen.Application.Abstractions.Errors;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Auth;
using Atilen.Application.Coaches.Appointments;
using Atilen.Application.OfficialSheets;
using Atilen.Application.Sync;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Atilen.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var assembly = typeof(DependencyInjection).Assembly;

        services.AddValidatorsFromAssembly(assembly, includeInternalTypes: true);

        // Servicios internos compartidos por varios handlers.
        services.AddScoped<AccountStores>();
        services.AddScoped<AccountSignIn>();
        services.AddScoped<Clubs.Roster.RosterStores>();
        services.AddScoped<IErrorMessageResolver, ErrorMessageResolver>();
        services.AddSingleton<ISyncProgress, SyncProgress>();
        services.AddSingleton<Jobs.IJobProgress, Jobs.JobProgress>();
        services.AddSingleton<Presence.PresenceBoard>();
        services.AddSingleton<Auth.PasswordResetLimiter>();
        services.AddSingleton<Auth.VerificationLinkLimiter>();
        services.AddSingleton<Privacy.Export.DataExportLimiter>();
        services.AddScoped<Privacy.Export.PersonalDataArchive>();
        services.AddScoped<Privacy.Deletion.ClubClosure>();
        services.AddScoped<Auth.Verification.AccountVerificationSender>();
        services.AddSingleton<Search.SearchIndexHolder>();
        services.AddSingleton<Common.PhotoAccessMemo>();
        services.AddScoped<AppointmentRedemption>();
        services.AddScoped<Attendance.BoxOfficeAccess>();
        services.AddScoped<Attendance.HomeFixtures>();
        services.AddScoped<Attendance.BoxOfficeView>();
        services.AddScoped<Reschedules.RescheduleAccess>();
        services.AddScoped<Federations.FederationDirectory>();
        services.AddScoped<Reschedules.RescheduleView>();
        services.AddScoped<Reschedules.RescheduleNotices>();
        services.AddScoped<Reschedules.RescheduleWork>();
        services.AddScoped<Personal.FollowCards>();
        services.AddScoped<Licensing.ILicenseGate, Licensing.LicenseGate>();
        services.AddSingleton<Licensing.LicensingCatalogCache>();
        services.AddScoped<Admin.FootballSyncSettingsReader>();
        services.AddScoped<Seasons.ISeasonContext, Seasons.SeasonContext>();
        services.TryAddScoped<Seasons.ISeasonRequest, Seasons.NoSeasonRequest>();
        services.AddScoped<Licensing.ILicensingCatalog, Licensing.LicensingCatalog>();
        services.AddScoped<Licensing.LicenseDescriber>();
        services.AddScoped<Videos.ClubVideoSpace>();
        services.AddScoped<Videos.VideoStorageAlerts>();
        services.AddScoped<Licensing.LicenseCheckoutCompletion>();
        services.AddScoped<Licensing.LicenseAccounts>();
        services.AddScoped<Licensing.LicenseSubscriptions>();
        services.AddScoped<Licensing.ClubLicenseBilling>();
        services.AddScoped<Alerts.LicenseAlertSync>();
        services.AddScoped<Referees.MatchOfficialsWriter>();
        services.AddScoped<Referees.MatchOfficialsBuilder>();
        services.AddScoped<Referees.RefereeClipCards>();
        services.AddScoped<Referees.RefereeClipAttacher>();
        services.AddScoped<Moderation.CommentModeration>();
        services.AddScoped<Stats.Predictions.ForecastSources>();
        services.AddSingleton<Stats.Predictions.LeagueForecastCache>();
        services.AddScoped<OfficialSheetLocator>();
        services.AddScoped<Videos.Processing.VideoProcessor>();
        services.AddScoped<Highlights.HighlightRenderer>();
        services.AddScoped<Highlights.HighlightCards>();
        services.AddScoped<Highlights.HighlightSending>();
        services.AddScoped<Highlights.HighlightAllowances>();
        services.AddScoped<Highlights.HighlightCoverRelease>();
        services.AddScoped<Videos.Analysis.VideoAnalysisQueue>();
        services.AddScoped<Videos.Analysis.VideoAnalysisProcessor>();
        services.AddScoped<Videos.Analysis.VideoAnalysisReader>();
        services.AddScoped<Performances.OfficialSheetRatings>();
        services.AddScoped<Squads.MatchSheet.MatchSheetWriter>();
        services.AddScoped<Squads.Suspensions.SuspensionReader>();
        services.AddScoped<Squads.Suspensions.StaffDisciplineReader>();
        services.AddScoped<Squads.SquadPlayerMerger>();
        services.AddScoped<Squads.SquadRosterReconciliation>();
        services.AddScoped<Squads.Injuries.InjuryCarryOver>();
        services.AddScoped<Squads.FederationRoster.FederationRosterTargets>();
        services.AddSingleton<OfficialSheets.OfficialSheetSyncMemory>();
        services.AddScoped<IPublicSheetSource, FederationSheetSource>();
        services.AddSingleton<Common.PublicDataCache>();
        services.AddScoped<Audit.IAuditLog, Audit.AuditLog>();
        services.AddScoped<Admin.AdminSignInAudit>();
        // Sin infraestructura (algunas pruebas) las consultas leen igual; la de EF Core la sustituye.
        services.TryAddScoped<IReadScope, NoReadScope>();

        var handlerTypes = assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false });

        foreach (var handlerType in handlerTypes)
        {
            foreach (var contract in handlerType.GetInterfaces().Where(i => i.IsGenericType))
            {
                var definition = contract.GetGenericTypeDefinition();

                if (definition == typeof(ICommandHandler<,>))
                {
                    var concrete = handlerType;
                    var decorator = typeof(ValidatingCommandHandler<,>).MakeGenericType(contract.GetGenericArguments());

                    services.AddScoped(concrete);
                    services.AddScoped(contract, provider =>
                        ActivatorUtilities.CreateInstance(provider, decorator, provider.GetRequiredService(concrete)));
                }
                else if (definition == typeof(IQueryHandler<,>))
                {
                    var concrete = handlerType;
                    var decorator = typeof(ReadOnlyQueryHandler<,>).MakeGenericType(contract.GetGenericArguments());

                    services.AddScoped(concrete);
                    services.AddScoped(contract, provider =>
                        ActivatorUtilities.CreateInstance(provider, decorator, provider.GetRequiredService(concrete)));
                }
            }
        }

        return services;
    }
}
