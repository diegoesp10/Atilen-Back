using Atilen.Repository.Admin;
using Atilen.Repository.Auth;
using Atilen.Repository.Clubs;
using Atilen.Repository.Coaches;
using Atilen.Repository.Competitions;
using Atilen.Repository.Matches;
using Atilen.Repository.Players;
using Atilen.Repository.Squads;
using Atilen.Repository.Stats;
using Atilen.Repository.Teams;
using Atilen.Repository.Videos;
using Microsoft.Extensions.DependencyInjection;

namespace Atilen.Repository;

public static class DependencyInjection
{
    public static IServiceCollection AddRepositoryLayer(this IServiceCollection services)
    {
        services.AddScoped<IAuthRepository, AuthRepository>();
        services.AddScoped<IPasskeysRepository, PasskeysRepository>();
        services.AddScoped<Search.ISearchRepository, Search.SearchRepository>();
        services.AddScoped<IPlayersRepository, PlayersRepository>();
        services.AddScoped<ICoachesRepository, CoachesRepository>();
        services.AddScoped<IClubsRepository, ClubsRepository>();
        services.AddScoped<ISquadsRepository, SquadsRepository>();
        services.AddScoped<ICompetitionsRepository, CompetitionsRepository>();
        services.AddScoped<ITeamsRepository, TeamsRepository>();
        services.AddScoped<IMatchesRepository, MatchesRepository>();
        services.AddScoped<IVideosRepository, VideosRepository>();
        services.AddScoped<Highlights.IHighlightsRepository, Highlights.HighlightsRepository>();
        services.AddScoped<IVideoAdminRepository, VideoAdminRepository>();
        services.AddScoped<IVideoAnalysisRepository, VideoAnalysisRepository>();
        services.AddScoped<Passes.IPassesRepository, Passes.PassesRepository>();
        services.AddScoped<Attendance.IAttendanceRepository, Attendance.AttendanceRepository>();
        services.AddScoped<Reschedules.IReschedulesRepository, Reschedules.ReschedulesRepository>();
        services.AddScoped<Federations.IFederationsRepository, Federations.FederationsRepository>();
        services.AddScoped<IStatsRepository, StatsRepository>();
        services.AddScoped<IAdminRepository, AdminRepository>();
        services.AddScoped<Privacy.IPrivacyRepository, Privacy.PrivacyRepository>();
        services.AddScoped<Privacy.IMyDataRepository, Privacy.MyDataRepository>();
        services.AddScoped<Pilot.IPilotRequestsRepository, Pilot.PilotRequestsRepository>();
        services.AddScoped<Licensing.ILicensingRepository, Licensing.LicensingRepository>();
        services.AddScoped<Alerts.IAlertsRepository, Alerts.AlertsRepository>();
        services.AddScoped<Push.IPushRepository, Push.PushRepository>();
        services.AddScoped<Referees.IRefereesRepository, Referees.RefereesRepository>();
        services.AddScoped<Referees.IRefereeClipMediaRepository, Referees.RefereeClipMediaRepository>();
        services.AddScoped<Moderation.IModerationRepository, Moderation.ModerationRepository>();
        services.AddScoped<Audit.IAuditRepository, Audit.AuditRepository>();
        services.AddScoped<Presence.IPresenceRepository, Presence.PresenceRepository>();
        services.AddScoped<Trainings.ITrainingsRepository, Trainings.TrainingsRepository>();
        services.AddScoped<Personal.IPersonalRepository, Personal.PersonalRepository>();

        return services;
    }
}
