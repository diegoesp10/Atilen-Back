using Atilen.Application.Privacy.Deletion;
using Atilen.Domain.Alerts;
using Atilen.Domain.Coaches;
using Atilen.Domain.Referees;
using Atilen.Domain.Squads;
using Atilen.Domain.Trainings;
using Atilen.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Atilen.Infrastructure.Privacy;

// Lo que se borra al cumplirse la baja, en una transacción con los cambios del caso de uso. Las sesiones, los dispositivos
// push y sus ajustes se van solos con la cuenta de Identity (clave ajena en cascada); los recortes de las jugadas que ya
// no tiene nadie los recoge el trabajo de recortes.
internal sealed class PersonalDataEraser(AppDbContext db) : IPersonalDataEraser
{
    public Task<ErasedFiles> EraseAndSaveAsync(ErasureTarget target, CancellationToken cancellationToken) =>
        // La base reintenta los fallos pasajeros (EnableRetryOnFailure): con una transacción propia, todo el bloque.
        db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var injuryDocuments = target.SquadPlayerIds.Count > 0 ? await EraseInjuriesAsync(target.SquadPlayerIds, cancellationToken) : [];
            var qualificationDocuments = target.CoachId is { } coachId ? await EraseCoachAsync(coachId, target.CoachName, cancellationToken) : [];
            if (target.PlayerId is { } playerId) await ErasePlayerAsync(playerId, cancellationToken);
            if (target.ClubId is { } clubId) await EraseClubAsync(clubId, cancellationToken);
            await db.MatchPassRequests.Where(r => r.RequesterUserId == target.UserId).ExecuteDeleteAsync(cancellationToken);
            // Sus elecciones de cookies se quedan hasta su plazo, para poder demostrarlas, pero sin enlace a la cuenta.
            await db.CookieConsents.Where(c => c.UserId == target.UserId)
                .ExecuteUpdateAsync(set => set.SetProperty(c => c.UserId, (Guid?)null), cancellationToken);

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new ErasedFiles(injuryDocuments, qualificationDocuments);
        });

    // Sus lesiones, con sus documentos y las propuestas que salieron de las crónicas (se anotaron con su consentimiento).
    private async Task<IReadOnlyList<string>> EraseInjuriesAsync(IReadOnlyCollection<Guid> squadPlayerIds, CancellationToken cancellationToken)
    {
        var injuries = db.PlayerInjuries.Where(i => squadPlayerIds.Contains(i.SquadPlayerId));
        var keys = await db.InjuryDocuments.Where(d => injuries.Any(i => i.Id == d.InjuryId)).Select(d => d.StorageKey).ToListAsync(cancellationToken);

        // Las recaídas y las continuaciones se enlazan entre lesiones (sin cascada): primero se sueltan.
        await db.PlayerInjuries.Where(i => i.RelapseOfInjuryId != null && injuries.Any(x => x.Id == i.RelapseOfInjuryId))
            .ExecuteUpdateAsync(set => set.SetProperty(i => i.RelapseOfInjuryId, (Guid?)null), cancellationToken);
        await db.PlayerInjuries.Where(i => i.ContinuesInjuryId != null && injuries.Any(x => x.Id == i.ContinuesInjuryId))
            .ExecuteUpdateAsync(set => set.SetProperty(i => i.ContinuesInjuryId, (Guid?)null), cancellationToken);

        await db.InjuryDocuments.Where(d => injuries.Any(i => i.Id == d.InjuryId)).ExecuteDeleteAsync(cancellationToken);
        await db.Set<InjuryProposal>().Where(p => squadPlayerIds.Contains(p.SquadPlayerId)).ExecuteDeleteAsync(cancellationToken);
        await injuries.ExecuteDeleteAsync(cancellationToken);
        return keys;
    }

    private async Task ErasePlayerAsync(Guid playerId, CancellationToken cancellationToken)
    {
        await db.Follows.Where(f => f.PlayerId == playerId).ExecuteDeleteAsync(cancellationToken);
        await db.Highlights.Where(h => h.OwnerPlayerId == playerId).ExecuteDeleteAsync(cancellationToken);
        await db.Set<Alert>().Where(a => a.PlayerId == playerId).ExecuteDeleteAsync(cancellationToken);
        await db.MatchVideoViews.Where(v => v.PlayerId == playerId).ExecuteDeleteAsync(cancellationToken);
        await db.PerformanceSuggestions.Where(s => s.PlayerId == playerId).ExecuteDeleteAsync(cancellationToken);
    }

    // Del club cerrado: sus avisos y lo que vio. Sus plantillas, ventas de
    // pases y cobros quedan (cerradas o bloqueadas) hasta su plazo.
    private async Task EraseClubAsync(Guid clubId, CancellationToken cancellationToken)
    {
        await db.Set<Alert>().Where(a => a.ClubId == clubId).ExecuteDeleteAsync(cancellationToken);
        await db.MatchVideoViews.Where(v => v.ClubId == clubId).ExecuteDeleteAsync(cancellationToken);
    }

    // Lo suyo se borra; lo que dejó en las plantillas (lesiones que anotó, entrenamientos, notas a árbitros...) es del club
    // y sigue, a nombre de «Técnico dado de baja».
    private async Task<IReadOnlyList<string>> EraseCoachAsync(Guid coachId, string? coachName, CancellationToken cancellationToken)
    {
        var keys = await db.CoachQualifications.Where(q => q.CoachId == coachId && q.Document != null)
            .Select(q => q.Document!.StorageKey).ToListAsync(cancellationToken);
        await db.CoachQualifications.Where(q => q.CoachId == coachId).ExecuteDeleteAsync(cancellationToken);

        // Su biblioteca: las copias de sus ejercicios en entrenamientos y sesiones se quedan enteras y sin enlace.
        var exercises = db.Exercises.Where(e => e.CoachId == coachId);
        await db.Set<TrainingItem>().Where(i => i.ExerciseId != null && exercises.Any(e => e.Id == i.ExerciseId))
            .ExecuteUpdateAsync(set => set.SetProperty(i => i.ExerciseId, (Guid?)null), cancellationToken);
        await db.Set<PlannedSessionItem>().Where(i => i.ExerciseId != null && exercises.Any(e => e.Id == i.ExerciseId))
            .ExecuteUpdateAsync(set => set.SetProperty(i => i.ExerciseId, (Guid?)null), cancellationToken);
        await db.PlannedSessions.Where(s => s.CoachId == coachId).ExecuteDeleteAsync(cancellationToken);
        await exercises.ExecuteDeleteAsync(cancellationToken);

        await db.Follows.Where(f => f.CoachId == coachId).ExecuteDeleteAsync(cancellationToken);
        await db.Highlights.Where(h => h.OwnerCoachId == coachId).ExecuteDeleteAsync(cancellationToken);
        await db.Set<Alert>().Where(a => a.CoachId == coachId).ExecuteDeleteAsync(cancellationToken);
        await db.MatchVideoViews.Where(v => v.CoachId == coachId).ExecuteDeleteAsync(cancellationToken);

        // Su nombre, donde quedó copiado: las notas públicas a los árbitros y las jugadas que mandó (con su aviso).
        await db.Set<RefereeRating>().Where(r => r.RatedByCoachId == coachId)
            .ExecuteUpdateAsync(set => set.SetProperty(r => r.RaterName, Coach.DeletedName), cancellationToken);
        if (!string.IsNullOrEmpty(coachName))
        {
            var keysOfSent = (await db.Highlights.Where(h => h.SentByCoachId == coachId).Select(h => h.Id).ToListAsync(cancellationToken))
                .Select(id => $"highlight:{id}")
                .ToList();
            await db.Set<Alert>().Where(a => a.Kind == AlertKind.HighlightReceived && keysOfSent.Contains(a.Key))
                .ExecuteUpdateAsync(set => set.SetProperty(a => a.Message, a => a.Message.Replace(coachName, Coach.DeletedName)), cancellationToken);
        }
        await db.Highlights.Where(h => h.SentByCoachId == coachId)
            .ExecuteUpdateAsync(set => set.SetProperty(h => h.SentByName, Coach.DeletedName), cancellationToken);

        return keys;
    }
}
