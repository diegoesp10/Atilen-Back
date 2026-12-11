using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common;
using Atilen.Domain.Competitions;
using Atilen.Domain.Licensing;
using Atilen.Domain.Matches;
using Atilen.Domain.OfficialSheets;
using Atilen.Domain.Performances;
using Atilen.Domain.Players;
using Atilen.Domain.Squads;
using Atilen.Domain.Standings;
using Atilen.Domain.Teams;
using Atilen.Domain.Videos;
using Atilen.Infrastructure.Licensing;
using Atilen.Infrastructure.Persistence;
using Atilen.Infrastructure.Persistence.Stores;
using Atilen.Infrastructure.RealData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Atilen.Infrastructure;

internal static class PersistenceRegistration
{
    public static void AddPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Falta la cadena de conexión ConnectionStrings:Default (SQL Server).");
        var realDataConnection = configuration.GetConnectionString("RealData") is { Length: > 0 } realData
            ? realData
            : throw new InvalidOperationException("Falta la cadena de conexión ConnectionStrings:RealData (base de datos reales que comparten los entornos).");

        // SQL Server. Varios agregados cargan dos colecciones a la vez (plantilla: staff y fichas; acta oficial: líneas y
        // sucesos): en consultas separadas se evita el producto cartesiano de una sola JOIN. Reintentos ante errores
        // transitorios (arranque del servidor, cortes breves de red).
        services.AddSingleton<Search.SearchIndexInvalidator>();
        Push.PushRegistration.AddPush(services, configuration);
        // La base del entorno o, en las descargas, la de los datos reales (RealDataAmbient).
        services.AddSingleton(new RealDataConnections(connectionString, realDataConnection));
        services.AddScoped<DatabaseTarget>();
        services.AddDbContext<AppDbContext>((sp, options) => options
            .UseSqlServer(sp.GetRequiredService<DatabaseTarget>().RealData ? realDataConnection : connectionString, sql => sql
                .UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery)
                .EnableRetryOnFailure(maxRetryCount: 5, maxRetryDelay: TimeSpan.FromSeconds(10), errorNumbersToAdd: null)
                .CommandTimeout(60))
            .AddInterceptors(sp.GetRequiredService<Search.SearchIndexInvalidator>(), sp.GetRequiredService<Push.PushAlertInterceptor>()));
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<AppDbContext>());
        services.Replace(ServiceDescriptor.Scoped<Atilen.Application.Abstractions.Messaging.IReadScope, DbReadScope>());
        services.AddDbContext<RealDataDbContext>(options => options.UseSqlServer(realDataConnection, sql => sql.CommandTimeout(120)));

        // El bloqueo de las descargas de datos reales lo pide la API al arrancar (AddBackgroundWork); aquí solo se sabe
        // si este proceso lo tiene.
        services.AddOptions<RealDataOptions>().Bind(configuration.GetSection(RealDataOptions.SectionName));
        services.AddSingleton<RealDataLease>();
        services.AddSingleton<IRealDataLease>(sp => sp.GetRequiredService<RealDataLease>());
        services.AddSingleton<RealDataCopier>();
        services.AddScoped<Atilen.Application.Abstractions.RealData.IRealData, RealDataGateway>();
        services.AddScoped<Atilen.Application.Abstractions.RealData.IEnvironmentData, EnvironmentDataGateway>();

        services.AddScoped<IPlayerStore, PlayerStore>();
        services.AddScoped<ICoachStore, CoachStore>();
        services.AddScoped<ICoachQualificationStore, CoachQualificationStore>();
        services.AddScoped<ISquadStore, SquadStore>();
        services.AddScoped<IInjuryStore, InjuryStore>();
        services.AddScoped<IInjuryTypeStore, InjuryTypeStore>();
        services.AddScoped<IBodySiteStore, BodySiteStore>();
        services.AddScoped<IInjuryDocumentStore, InjuryDocumentStore>();
        services.AddScoped<ITeamMatchStatsStore, TeamMatchStatsStore>();
        services.AddScoped<ITeamStore, TeamStore>();
        services.AddScoped<ICompetitionStore, CompetitionStore>();
        services.AddScoped<ITerritoryStore, TerritoryStore>();
        services.AddScoped<IMatchStore, MatchStore>();
        services.AddScoped<IMatchPreviewCheckStore, MatchPreviewCheckStore>();
        services.AddScoped<IStandingStore, StandingStore>();
        services.AddScoped<IPerformanceStore, PerformanceStore>();
        services.AddScoped<IPerformanceSuggestionStore, SuggestionStore>();
        services.AddScoped<IClubStore, ClubStore>();
        services.AddScoped<IClubInvitationStore, ClubInvitationStore>();
        services.AddScoped<Atilen.Domain.Pilot.IPilotRequestStore, PilotRequestStore>();
        services.AddScoped<ICoachAppointmentStore, CoachAppointmentStore>();
        services.AddScoped<IOfficialSheetStore, OfficialSheetStore>();
        services.AddScoped<Atilen.Domain.Sanctions.ICommitteeSanctionStore, Atilen.Infrastructure.Sanctions.CommitteeSanctionStore>();
        services.AddScoped<Atilen.Domain.MatchReports.IMatchReportStore, Atilen.Infrastructure.MatchReports.MatchReportStore>();
        services.AddScoped<Atilen.Domain.Squads.IInjuryProposalStore, Atilen.Infrastructure.Squads.InjuryProposalStore>();
        services.AddScoped<IMatchVideoStore, MatchVideoStore>();
        services.AddScoped<IMatchVideoAnalysisStore, MatchVideoAnalysisStore>();
        services.AddScoped<IMatchVideoViewStore, MatchVideoViewStore>();
        services.AddScoped<IVideoAnalyzerHeartbeatStore, VideoAnalyzerHeartbeatStore>();
        services.AddScoped<IVideoUploadStore, VideoUploadStore>();
        services.AddScoped<Atilen.Domain.Highlights.IHighlightClipStore, HighlightClipStore>();
        services.AddScoped<Atilen.Domain.Highlights.IHighlightStore, HighlightStore>();
        services.AddScoped<Atilen.Domain.Trainings.IExerciseStore, ExerciseStore>();
        services.AddScoped<Atilen.Domain.Trainings.ITrainingStore, TrainingStore>();
        services.AddScoped<Atilen.Domain.Trainings.IPlannedSessionStore, PlannedSessionStore>();
        services.AddScoped<Atilen.Domain.Follows.IFollowStore, FollowStore>();
        services.AddScoped<Atilen.Domain.Trainings.ICallUpStore, CallUpStore>();
        services.AddScoped<Atilen.Domain.Trainings.ITrialPlayerStore, TrialPlayerStore>();
        services.AddScoped<Atilen.Domain.Passes.IMatchPassStore, MatchPassStore>();
        services.AddScoped<Atilen.Domain.Passes.IMatchPassRequestStore, MatchPassRequestStore>();
        services.AddScoped<Atilen.Domain.Passes.IMatchPassPriceStore, MatchPassPriceStore>();
        services.AddScoped<Atilen.Domain.Passes.IPassSaleStore, PassSaleStore>();
        services.AddScoped<Atilen.Domain.Passes.IClubPayoutAccountStore, ClubPayoutAccountStore>();
        services.AddScoped<Atilen.Domain.Passes.IClubPayoutStore, ClubPayoutStore>();
        services.AddScoped<Atilen.Domain.Passes.IPassTransactionStore, PassTransactionStore>();
        services.AddScoped<Atilen.Domain.Attendance.IMatchAttendanceStore, MatchAttendanceStore>();
        services.AddScoped<Atilen.Domain.Attendance.IOwnMatchStore, OwnMatchStore>();
        services.AddScoped<Atilen.Domain.Reschedules.IMatchRescheduleStore, MatchRescheduleStore>();
        services.AddScoped<Atilen.Domain.Federations.IFederationContactStore, FederationContactStore>();
        services.AddScoped<ILicenseStore, LicenseStore>();
        services.AddScoped<Atilen.Domain.Alerts.IAlertStore, Atilen.Infrastructure.Alerts.AlertStore>();
        services.AddScoped<Atilen.Domain.Referees.IRefereeStore, Atilen.Infrastructure.Referees.RefereeStore>();
        services.AddScoped<Atilen.Domain.Moderation.IForbiddenWordStore, Atilen.Infrastructure.Moderation.ForbiddenWordStore>();
        services.AddScoped<Atilen.Domain.Competitions.ISeasonZoneStore, Persistence.Stores.SeasonZoneStore>();
        services.AddScoped<ILicensingSettingsStore, Atilen.Infrastructure.Licensing.LicensingSettingsStore>();
        services.AddScoped<Atilen.Domain.Competitions.IFootballSyncSettingsStore, FootballData.FootballSyncSettingsStore>();
        services.AddScoped<Atilen.Domain.Competitions.ISeasonYearStore, Persistence.Stores.SeasonYearStore>();
        services.AddScoped<Atilen.Domain.Privacy.ICookieStore, Privacy.CookieStore>();
        services.AddScoped<Atilen.Domain.Privacy.IAnalyticsStore, Privacy.AnalyticsStore>();
        services.AddScoped<Atilen.Application.Privacy.IAnalyticsReports, Privacy.AnalyticsReports>();
        services.AddScoped<Atilen.Domain.Audit.IAuditStore, Audit.AuditStore>();
        services.AddScoped<Atilen.Application.Audit.IAuditReports, Audit.AuditReports>();
        services.AddScoped<Atilen.Application.Privacy.Export.IPersonalDataReports, Privacy.PersonalDataReports>();
        services.AddScoped<Atilen.Domain.Privacy.IAccountDeletionStore, Privacy.AccountDeletionStore>();
        services.AddScoped<Atilen.Application.Privacy.Deletion.IPersonalDataEraser, Privacy.PersonalDataEraser>();
        services.AddScoped<Atilen.Application.Privacy.Retention.IClosedSquadEraser, Privacy.ClosedSquadEraser>();
        services.AddScoped<Atilen.Application.Privacy.Retention.IExpiredDataEraser, Privacy.ExpiredDataEraser>();
    }
}
