using System.Text.Json.Serialization;
using Atilen.Application.Abstractions.Identity;

namespace Atilen.Application.Privacy.Export;

// De quién son los datos: la cuenta que los pide, con su perfil.
public sealed record PersonalDataSubject(Guid UserId, AccountType Type, Guid? PlayerId, Guid? CoachId, Guid? ClubId);

// Todo lo que Atilen guarda de una cuenta, tal como va en datos.json. Las listas que no tocan a su tipo de cuenta van
// vacías; los ficheros llevan la ruta dentro del ZIP.
public sealed record PersonalData(
    DateTimeOffset GeneratedAt,
    ExportedAccount Account,
    ExportedPlayer? Player,
    ExportedCoach? Coach,
    ExportedClub? Club,
    ExportedLicense? License,
    IReadOnlyList<ExportedSquad> Squads,
    IReadOnlyList<ExportedInjury> Injuries,
    IReadOnlyList<ExportedQualification> Qualifications,
    IReadOnlyList<ExportedAppointment> Appointments,
    IReadOnlyList<ExportedClubTeam> ClubTeams,
    IReadOnlyList<ExportedPass> PassesGiven,
    IReadOnlyList<ExportedPass> PassesRedeemed,
    IReadOnlyList<ExportedPassRequest> PassRequests,
    IReadOnlyList<ExportedPassPurchase> PassPurchases,
    IReadOnlyList<ExportedPayout> Payouts,
    IReadOnlyList<ExportedFollow> Follows,
    IReadOnlyList<ExportedExercise> Exercises,
    IReadOnlyList<ExportedPlannedSession> PlannedSessions,
    IReadOnlyList<ExportedHighlight> Highlights,
    IReadOnlyList<ExportedVideo> Videos,
    IReadOnlyList<ExportedAlert> Alerts,
    IReadOnlyList<ExportedSession> Sessions,
    IReadOnlyList<ExportedPushDevice> PushDevices,
    IReadOnlyList<ExportedPasskey> Passkeys,
    IReadOnlyList<ExportedCookieConsent> CookieConsents,
    IReadOnlyList<ExportedActivity> Activity);

public sealed record ExportedAccount(
    string Email,
    AccountType Type,
    DateTimeOffset? RegisteredAt,
    DateTimeOffset? VerifiedAt,
    DateTimeOffset? PasswordChangedAt);

public sealed record ExportedPlayer(
    string DisplayName,
    string Position,
    DateOnly? BirthDate,
    bool PublicProfile,
    string? Photo);

public sealed record ExportedCoach(string DisplayName, string? Photo);

public sealed record ExportedClub(
    string Name,
    string? Community,
    IReadOnlyDictionary<string, string> SocialLinks,
    int SheetPassPriceCents,
    int VideoPassPriceCents);

public sealed record ExportedLicense(
    string Holder,
    DateOnly TrialEndsOn,
    DateOnly? PaidUntil,
    string? Interval,
    bool AutoRenew,
    int StaffSeats,
    int Teams,
    int StoragePacks,
    DateTimeOffset CreatedAt,
    IReadOnlyList<ExportedPayment> Payments);

public sealed record ExportedPayment(
    string Kind,
    string Interval,
    int Months,
    int AmountCents,
    string Currency,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? PaidAt,
    string? FailureReason);

public sealed record ExportedSquad(
    string Club,
    string Team,
    string Season,
    string Role,
    string? NameInSquad,
    int? ShirtNumber,
    string? Status,
    DateTimeOffset JoinedAt,
    DateTimeOffset? LeftAt);

public sealed record ExportedInjury(
    string Team,
    string Season,
    string Type,
    string? Site,
    string? Side,
    string? Grade,
    string? Mechanism,
    string? Reason,
    string? Occasion,
    DateOnly StartedOn,
    DateOnly? ExpectedReturnOn,
    DateOnly? ReturnedOn,
    IReadOnlyList<ExportedDocument> Documents);

public sealed record ExportedDocument(string Kind, string FileName, long SizeBytes, string? Note, DateTimeOffset UploadedAt, string? File);

public sealed record ExportedQualification(
    string Kind,
    string Title,
    string? Institution,
    int? StartYear,
    int? EndYear,
    bool InProgress,
    string? Details,
    bool IsPublic,
    bool ShowsDocument,
    ExportedDocument? Document);

public sealed record ExportedAppointment(
    string Club,
    string Team,
    string Season,
    string CoachName,
    string? Email,
    string Role,
    DateOnly ValidFrom,
    DateOnly ValidUntil,
    DateTimeOffset CreatedAt,
    DateTimeOffset? RedeemedAt,
    DateTimeOffset? RevokedAt);

public sealed record ExportedClubTeam(string Team, int StoragePacks, DateTimeOffset AddedAt);

public sealed record ExportedPass(
    string Match,
    bool IncludesSheet,
    bool IncludesVideo,
    bool AllowsDownload,
    int PriceCents,
    string Currency,
    string? Recipient,
    string? SentTo,
    string? RedeemedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? RedeemedAt,
    DateTimeOffset? RevokedAt);

public sealed record ExportedPassRequest(
    string Match,
    bool WantsSheet,
    bool WantsVideo,
    string? Message,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? DecidedAt);

public sealed record ExportedPassPurchase(string Match, int AmountCents, string Currency, DateTimeOffset PaidAt);

public sealed record ExportedPayout(
    int AmountCents,
    string Currency,
    string Status,
    bool Automatic,
    string? BankLast4,
    string RequestedBy,
    DateTimeOffset RequestedAt,
    DateTimeOffset? PaidAt,
    string? FailureReason);

public sealed record ExportedFollow(string Kind, string Team, string? Player, string? Note, DateTimeOffset CreatedAt);

public sealed record ExportedExercise(
    string Name,
    string Type,
    int DurationMinutes,
    string? Description,
    string? Material,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record ExportedPlannedSession(
    string Kind,
    string Title,
    DateTimeOffset StartsAt,
    int DurationMinutes,
    string? Location,
    string? Notes,
    IReadOnlyList<string> Exercises);

public sealed record ExportedHighlight(
    string Title,
    string Match,
    decimal StartSeconds,
    decimal EndSeconds,
    string Kind,
    string Origin,
    string? SentBy,
    DateTimeOffset CreatedAt);

public sealed record ExportedVideo(
    string Match,
    string Title,
    string FileName,
    long SizeBytes,
    string Status,
    DateTimeOffset UploadedAt,
    DateTimeOffset? DeletedAt);

public sealed record ExportedAlert(
    string Kind,
    string Title,
    string Message,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReadAt,
    DateTimeOffset? ResolvedAt);

public sealed record ExportedSession(
    bool Persistent,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastUsedAt,
    DateTimeOffset? ClosedAt,
    string? ClosedBecause);

public sealed record ExportedPushDevice(string Label, DateTimeOffset CreatedAt, DateTimeOffset? LastPushAt);

// Solo su nombre, cuándo se dio de alta y si está sincronizada: la clave pública no dice nada de nadie y lo biométrico nunca
// sale del dispositivo.
public sealed record ExportedPasskey(string Name, DateTimeOffset CreatedAt, bool Synced);

public sealed record ExportedCookieConsent(bool Analytics, string Action, string PolicyVersion, DateTimeOffset CreatedAt);

public sealed record ExportedActivity(DateTimeOffset OccurredAt, string Action, string Summary, string? Detail);

// Un fichero que va dentro del ZIP: dónde y de qué almacén se saca. La clave del almacén nunca sale en datos.json.
public sealed record PersonalFile(string ArchivePath, PersonalFileSource Source, [property: JsonIgnore] string StorageKey);

public enum PersonalFileSource
{
    Photo = 1,
    QualificationDocument = 2,
    InjuryDocument = 3,
}

public sealed record PersonalDataSnapshot(PersonalData Data, IReadOnlyList<PersonalFile> Files);

public interface IPersonalDataReports
{
    // Null si la cuenta ya no existe.
    Task<PersonalDataSnapshot?> ReadAsync(PersonalDataSubject subject, DateTimeOffset now, CancellationToken cancellationToken);
}

// Lo que devuelve la descarga: el ZIP, que se borra al cerrarlo.
public sealed record PersonalDataArchiveFile(Stream Content, string FileName);
