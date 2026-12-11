namespace Atilen.Api.Endpoints;

public static class EndpointExtensions
{
    public static IEndpointRouteBuilder MapAtilenEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapAuthEndpoints();
        app.MapPasskeyEndpoints();
        app.MapMyDataEndpoints();
        app.MapClubEndpoints();
        app.MapAlertEndpoints();
        app.MapPushEndpoints();
        app.MapCoachEndpoints();
        app.MapCoachQualificationEndpoints();
        app.MapSquadEndpoints();
        app.MapPlayerEndpoints();
        app.MapCompetitionEndpoints();
        app.MapTeamEndpoints();
        app.MapMatchEndpoints();
        app.MapRefereeEndpoints();
        app.MapModerationEndpoints();
        app.MapPassEndpoints();
        app.MapAttendanceEndpoints();
        app.MapRescheduleEndpoints();
        app.MapFederationEndpoints();
        app.MapStatsEndpoints();
        app.MapAdminEndpoints();
        app.MapLicensingEndpoints();
        app.MapPrivacyEndpoints();
        app.MapPilotRequestEndpoints();
        app.MapSearchEndpoints();
        app.MapPresenceEndpoints();
        app.MapTrainingEndpoints();
        app.MapPersonalEndpoints();

        return app;
    }
}
