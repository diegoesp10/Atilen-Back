using Atilen.Application.Auth.Passkeys;
using Atilen.Application.Privacy.Export;
using Atilen.Domain.Alerts;
using Atilen.Domain.Push;
using Atilen.Infrastructure.Identity;
using Atilen.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Atilen.Infrastructure.Privacy;

// Lo que Atilen guarda de una cuenta, para «Descargar mis datos». Solo lee: cada parte filtra por la cuenta o por su
// perfil (jugador, técnico o club), nunca por lo que llegue de fuera. Los nombres (equipos, temporadas, partidos) se
// resuelven al final, de una vez.
internal sealed partial class PersonalDataReports(AppDbContext db) : IPersonalDataReports
{
    public async Task<PersonalDataSnapshot?> ReadAsync(PersonalDataSubject subject, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == subject.UserId, cancellationToken);
        if (user is null) return null;

        var labels = new PersonalDataLabels(db);
        var files = new List<PersonalFile>();

        var profile = await ProfileAsync(subject, files, cancellationToken);
        var squads = await SquadsAsync(subject, labels, cancellationToken);
        var injuries = await InjuriesAsync(subject, labels, files, cancellationToken);
        var qualifications = await QualificationsAsync(subject, files, cancellationToken);
        var appointments = await AppointmentsAsync(subject, labels, cancellationToken);
        var clubTeams = await ClubTeamsAsync(subject, labels, cancellationToken);
        var license = await LicenseAsync(subject, cancellationToken);
        var passes = await PassesAsync(subject, labels, cancellationToken);
        var payouts = await PayoutsAsync(subject, cancellationToken);
        var tools = await ToolsAsync(subject, labels, cancellationToken);

        await labels.LoadAsync(cancellationToken);

        var data = new PersonalData(
            now,
            new ExportedAccount(user.Email ?? string.Empty, subject.Type, user.ConfirmedAt, profile.VerifiedAt, user.PasswordChangedAt),
            profile.Player,
            profile.Coach,
            profile.Club,
            license,
            squads.Select(s => s(labels)).ToList(),
            injuries.Select(i => i(labels)).ToList(),
            qualifications,
            appointments.Select(a => a(labels)).ToList(),
            clubTeams.Select(t => t(labels)).ToList(),
            passes.Given.Select(p => p(labels)).ToList(),
            passes.Redeemed.Select(p => p(labels)).ToList(),
            passes.Requests.Select(r => r(labels)).ToList(),
            passes.Purchases.Select(p => p(labels)).ToList(),
            payouts,
            tools.Follows.Select(f => f(labels)).ToList(),
            tools.Exercises,
            tools.PlannedSessions,
            tools.Highlights.Select(h => h(labels)).ToList(),
            tools.Videos.Select(v => v(labels)).ToList(),
            await AlertsAsync(subject, cancellationToken),
            await SessionsAsync(subject, cancellationToken),
            await PushDevicesAsync(subject, cancellationToken),
            await PasskeysAsync(subject, cancellationToken),
            await CookieConsentsAsync(subject, cancellationToken),
            await ActivityAsync(subject, cancellationToken));

        return new PersonalDataSnapshot(data, files);
    }

    private async Task<List<ExportedAlert>> AlertsAsync(PersonalDataSubject subject, CancellationToken cancellationToken)
    {
        var alerts = db.Set<Alert>().AsNoTracking();
        alerts = subject switch
        {
            { PlayerId: { } playerId } => alerts.Where(a => a.PlayerId == playerId),
            { CoachId: { } coachId } => alerts.Where(a => a.CoachId == coachId),
            { ClubId: { } clubId } => alerts.Where(a => a.ClubId == clubId && a.PlayerId == null && a.CoachId == null),
            _ => alerts.Where(_ => false),
        };

        return (await alerts.OrderByDescending(a => a.CreatedAt).ToListAsync(cancellationToken))
            .Select(a => new ExportedAlert(a.Kind.ToString(), a.Title, a.Message, a.CreatedAt, a.ReadAt, a.ResolvedAt))
            .ToList();
    }

    private async Task<List<ExportedSession>> SessionsAsync(PersonalDataSubject subject, CancellationToken cancellationToken) =>
        (await db.Set<AuthSession>().AsNoTracking()
            .Where(s => s.UserId == subject.UserId)
            .OrderByDescending(s => s.CreatedAt)
            .ToListAsync(cancellationToken))
        .Select(s => new ExportedSession(s.Persistent, s.CreatedAt, s.LastUsedAt, s.RevokedAt, s.RevokedReason))
        .ToList();

    private async Task<List<ExportedPushDevice>> PushDevicesAsync(PersonalDataSubject subject, CancellationToken cancellationToken) =>
        await db.Set<PushDevice>().AsNoTracking()
            .Where(d => d.UserId == subject.UserId)
            .OrderBy(d => d.CreatedAt)
            .Select(d => new ExportedPushDevice(d.Label, d.CreatedAt, d.LastPushAt))
            .ToListAsync(cancellationToken);

    private async Task<List<ExportedPasskey>> PasskeysAsync(PersonalDataSubject subject, CancellationToken cancellationToken) =>
        (await db.UserPasskeys.AsNoTracking()
            .Where(p => p.UserId == subject.UserId)
            .ToListAsync(cancellationToken))
        .Select(p => new ExportedPasskey(p.Data.Name ?? PasskeyPolicy.DefaultName, p.Data.CreatedAt, p.Data.IsBackedUp))
        .OrderBy(p => p.CreatedAt)
        .ToList();

    private async Task<List<ExportedCookieConsent>> CookieConsentsAsync(PersonalDataSubject subject, CancellationToken cancellationToken) =>
        (await db.CookieConsents.AsNoTracking()
            .Where(c => c.UserId == subject.UserId)
            .OrderBy(c => c.CreatedAt)
            .ToListAsync(cancellationToken))
        .Select(c => new ExportedCookieConsent(c.Analytics, c.Action.ToString(), c.PolicyVersion, c.CreatedAt))
        .ToList();

    private async Task<List<ExportedActivity>> ActivityAsync(PersonalDataSubject subject, CancellationToken cancellationToken) =>
        (await db.AuditEntries.AsNoTracking()
            .Where(e => e.ActorUserId == subject.UserId)
            .OrderByDescending(e => e.OccurredAt)
            .ToListAsync(cancellationToken))
        .Select(e => new ExportedActivity(e.OccurredAt, e.Action.ToString(), e.Summary, e.Detail))
        .ToList();
}
