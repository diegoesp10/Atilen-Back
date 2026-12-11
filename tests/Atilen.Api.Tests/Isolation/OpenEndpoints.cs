namespace Atilen.Api.Tests.Isolation;

// Endpoints que no reciben nada de otro club ni de otra cuenta, con el porqué. Tres clases:
// - Público: lo que puede ver cualquiera (la liga, los catálogos, los perfiles públicos), con o sin sesión.
// - Propio: solo lo de la cuenta que llama, que sale del token; ni la ruta ni el cuerpo llevan el identificador de algo
//   ajeno.
// - Credencial: el código o el enlace de la ruta es la llave (una invitación, un pase, la taquilla de la puerta): quien lo
//   tiene es porque se lo han dado.
// Un endpoint nuevo que reciba el identificador de algo de un club o de una cuenta no va aquí: va con su prueba en
// IsolationProbes.
internal static class OpenEndpoints
{
    private const string Mine = "Propio: lo de la cuenta que llama, sacado del token";
    private const string League = "Público: datos de la liga (equipos, partidos, clasificaciones y actas oficiales)";
    private const string Catalog = "Público: catálogo de la aplicación, igual para todos";
    private const string License = "Propio: la licencia del club o de la cuenta que llama";
    private const string Passkeys = "Propio: las passkeys de la cuenta que llama; la de la ruta se busca solo entre las suyas (lo prueba Each_account_manages_only_its_own_devices)";
    private const string Push = "Propio: los avisos push de la cuenta; los dispositivos se buscan por su dirección y su clave, que solo conoce su navegador, y solo entre los de la cuenta";
    private const string Door = "Credencial: el enlace de la taquilla de la puerta es la llave que el club da a quien cobra; que otro club no pueda crearlo ni quitarlo lo prueban CreateBoxOfficeDoorLink y RemoveBoxOfficeDoorLink";

    public static IReadOnlyDictionary<string, string> All { get; } = new Dictionary<string, string>
    {
        // Entrar, darse de alta y la cuenta.
        ["AdminLogin"] = "Público: la entrada del administrador (usuario, contraseña y segundo factor)",
        ["AdminVerifyMfa"] = "Público: el segundo factor de la entrada del administrador",
        ["Login"] = "Público: entrar con correo y contraseña",
        ["Logout"] = Mine,
        ["RefreshSession"] = "Propio: renueva la sesión de la cookie de quien llama",
        ["Register"] = "Público: darse de alta",
        ["GetRegistrationOptions"] = Catalog,
        ["SubmitPilotRequest"] = "Público: un club sin cuenta pide el piloto; solo guarda la solicitud y responde siempre igual",
        ["ResendVerification"] = "Público: reenvía el correo de verificación a la dirección indicada, sin decir si existe",
        ["VerifyAccount"] = "Credencial: el código del correo de verificación",
        ["RequestPasswordReset"] = "Público: manda el correo para cambiar la contraseña, sin decir si la cuenta existe",
        ["CheckPasswordReset"] = "Credencial: el código del correo para cambiar la contraseña",
        ["ResetPassword"] = "Credencial: el código del correo para cambiar la contraseña",
        ["GetMyAccount"] = Mine,
        ["GetPasswordStatus"] = Mine,
        ["ExportMyData"] = "Propio: los datos de la cuenta que llama, sacados del token (lo prueba Each_account_downloads_only_its_own_data)",
        ["RequestAccountDeletion"] = "Propio: la baja de la cuenta que llama, sacada del token y confirmada con su contraseña (lo prueba Privacy/AccountDeletionTests)",
        ["CancelAccountDeletion"] = "Público: cancelar la baja con el correo y la contraseña de la cuenta, como al entrar (lo prueba Privacy/AccountDeletionTests)",
        ["ChangePassword"] = "Propio: pide la contraseña actual",
        ["BeginPasskeySignIn"] = "Público: el reto para entrar con huella o cara, sin cuenta ni datos de nadie",
        ["PasskeySignIn"] = "Credencial: la firma del dispositivo con la passkey, como el email y la contraseña al entrar (lo prueba Auth/PasskeyTests)",
        ["ListPasskeys"] = Passkeys,
        ["BeginPasskeyRegistration"] = Passkeys,
        ["RegisterPasskey"] = "Propio: el reto del alta es de la cuenta que lo pidió (lo prueba A_registration_challenge_belongs_to_the_account_that_asked)",
        ["RenamePasskey"] = Passkeys,
        ["DeletePasskey"] = Passkeys,
        ["GetInvite"] = "Credencial: el código de invitación a una plantilla",
        ["GetClubInvitation"] = "Credencial: el código de invitación de un club",

        // Avisos, presencia, cookies y analítica.
        ["GetMyAlerts"] = Mine,
        ["MarkAllAlertsRead"] = Mine,
        ["GetMyAlertsClub"] = Mine,
        ["MarkAllAlertsReadClub"] = Mine,
        ["RecordPresence"] = Mine,
        ["EndPresence"] = Mine,
        ["GetCookiePolicy"] = Catalog,
        ["RecordCookieConsent"] = "Público: el consentimiento de cookies del navegador que llama",
        ["TrackAnalyticsEvents"] = "Público: eventos de uso, sin datos de nadie",
        ["GetPushConfig"] = Catalog,
        ["GetPushSettings"] = Push,
        ["SubscribePush"] = Push,
        ["CheckPushDevice"] = Push,
        ["RenewPush"] = Push,
        ["SetPushKind"] = Push,
        ["SendTestPush"] = Push,
        ["UnsubscribePush"] = Push,

        // Mi club: lo que no lleva ningún equipo ni nada creado en la ruta.
        ["GetMyClub"] = Mine,
        ["SetMyClubSocialLinks"] = Mine,
        ["GetMyClubFederations"] = Mine,
        ["SetMyClubCommunity"] = Mine,
        ["GetClubPassPrices"] = Mine,
        ["SetClubPassPrices"] = Mine,
        ["GetClubPassEarnings"] = Mine,
        ["ListClubPassRequests"] = Mine,
        ["GetClubPayouts"] = Mine,
        ["RequestClubPayout"] = Mine,
        ["StartPayoutOnboarding"] = Mine,
        ["GetClubCatalog"] = "Público: los clubes que se pueden dar de alta, sacados de la liga",

        // Mi técnico y mi jugador.
        ["ListMyExercises"] = Mine,
        ["ListPlannedSessions"] = Mine,
        ["UploadMyCoachPhoto"] = Mine,
        ["DeleteMyCoachPhoto"] = Mine,
        ["RedeemAppointment"] = "Credencial: el código de acceso del nombramiento que da el club",
        ["GetCoachProfile"] = "Público: el perfil del técnico (sus equipos y títulos públicos); los documentos de los títulos privados los prueba GetQualificationDocument",
        ["GetCoachPhoto"] = "Público: la foto del perfil público del técnico",
        ["GetPlayerDashboard"] = Mine,
        ["ListMyCallUps"] = Mine,
        ["ListMyPerformances"] = Mine,
        ["ListMySuggestions"] = Mine,
        ["ListMyTrainings"] = Mine,
        ["UploadMyPhoto"] = Mine,
        ["DeleteMyPhoto"] = Mine,
        ["SetMyPublicProfile"] = Mine,
        ["LeaveSquadAsPlayer"] = Mine,
        ["GetSquadInvite"] = "Credencial: el código de invitación a la plantilla",
        ["JoinSquadAsPlayer"] = "Credencial: el código de invitación a la plantilla",
        ["ListMySquads"] = Mine,
        ["ListMyReschedules"] = Mine,
        ["ListPendingRefereeRatings"] = Mine,
        ["ListFollows"] = Mine,
        ["GetFollowTargets"] = Mine,
        ["Follow"] = "Propio: seguir un equipo o un jugador de la liga, que son públicos",

        // Pases.
        ["ListMyPasses"] = Mine,
        ["ListGivenPasses"] = Mine,
        ["ListGiveableMatches"] = Mine,
        ["GetPassByCode"] = "Credencial: el código del pase",
        ["RedeemPass"] = "Credencial: el código del pase",

        // Licencias: las de quien llama (las sesiones de pago que crean las prueban LicensingProbes).
        ["GetLicensingPlans"] = Catalog,
        ["GetLicensingStatus"] = License,
        ["GetMySubscription"] = License,
        ["GetClubLicense"] = License,
        ["BeginLicenseCheckout"] = License,
        ["ChangeLicenseRenewal"] = License,
        ["CancelLicenseRenewal"] = License,
        ["ResumeLicenseRenewal"] = License,
        ["ChangeStaffSeats"] = License,
        ["GetMyLicense"] = License,
        ["BeginMyLicenseCheckout"] = License,
        ["ChangeMyLicenseRenewal"] = License,
        ["CancelMyLicenseRenewal"] = License,
        ["ResumeMyLicenseRenewal"] = License,
        ["StripeLicenseWebhook"] = "Público: lo llama Stripe; sin su firma no hace nada",

        // La taquilla de la puerta.
        ["GetDoorBoxOffice"] = Door,
        ["GetDoorBoxOfficeStamp"] = Door,
        ["OpenDoorBoxOffice"] = Door,
        ["RecordDoorBoxOfficeEntries"] = Door,
        ["CloseDoorBoxOffice"] = Door,

        // La liga y los catálogos.
        ["ListSeasons"] = League,
        ["ListCompetitions"] = League,
        ["GetCurrentMatchday"] = League,
        ["GetMatchday"] = League,
        ["GetLeagueTable"] = League,
        ["GetLeaguePrediction"] = League,
        ["GetLeaguePredictionEvolution"] = League,
        ["GetPreviewAccuracy"] = League,
        ["ListTeams"] = League,
        ["GetTeam"] = "Público: la página del equipo; de su plantilla solo dice si existe, si es pública y cuántos son, y las fotos las filtra PhotoAccess",
        ["GetTeamCrest"] = League,
        ["GetTeamFederations"] = League,
        ["ListTeamMatches"] = League,
        ["GetOfficialSheet"] = "Público: el acta oficial de la federación",
        ["GetMatchOfficials"] = "Público: los árbitros designados para el partido",
        ["GetMatchPreview"] = "Público: la previa, hecha con la clasificación y las actas oficiales",
        ["GetMatchVideosProgress"] = "Público: solo el estado y el avance de compresión de los vídeos cuyos identificadores se le pasan, que solo da ListMatchVideos (probado) a quien puede verlos; de un vídeo de otro partido no dice nada",
        ["ListRefereeCategories"] = League,
        ["ListReferees"] = League,
        ["GetReferee"] = "Público: la ficha del árbitro con las valoraciones y comentarios públicos (los ocultos por moderación no salen)",
        ["CheckRefereeComment"] = "Público: comprueba un texto contra la lista de palabras prohibidas, sin guardar nada",
        ["ListInjuryTypes"] = Catalog,
        ["ListBodySites"] = Catalog,
        ["GetTrainingCatalog"] = Catalog,
    };
}
