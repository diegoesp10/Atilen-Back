using Atilen.Application.Privacy.Retention;
using Atilen.Domain.Squads;
using Atilen.Domain.Trainings;
using Atilen.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Atilen.Infrastructure.Privacy;

// Una plantilla cerrada, entera y en una transacción. La fila de la plantilla se lleva en cascada casi todo (fichas, cuerpo
// técnico, ejercicios, pases con sus precios y solicitudes, los vídeos ya eliminados con su análisis y visionados,
// estadísticas); antes se borra a mano lo que la base no deja borrar en cascada (varios caminos hacia la misma fila) y se
// sueltan los enlaces que llegan desde fuera: la recaída anotada en otra temporada, el ejercicio copiado en otra sesión...
internal sealed class ClosedSquadEraser(AppDbContext db) : IClosedSquadEraser
{
    public Task<ClosedSquadFiles?> EraseAsync(Guid squadId, DateTimeOffset closedBefore, CancellationToken cancellationToken) =>
        // La base reintenta los fallos pasajeros (EnableRetryOnFailure): con una transacción propia, todo el bloque.
        db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var squad = db.Squads.Where(s => s.Id == squadId && s.ClosedAt != null && s.ClosedAt < closedBefore);
            if (!await squad.AnyAsync(cancellationToken) || await HasVideoFilesAsync(squadId, cancellationToken)) return null;

            var files = new ClosedSquadFiles(await Documents(squadId).AsNoTracking().Select(d => d.StorageKey).ToListAsync(cancellationToken));
            await EraseSquadPlayersLinksAsync(squadId, cancellationToken);
            await EraseInjuriesAsync(squadId, cancellationToken);
            await EraseTrainingsAsync(squadId, cancellationToken);
            await db.Performances.Where(p => p.SquadId == squadId).ExecuteDeleteAsync(cancellationToken);

            // Se comprueba otra vez al borrarla: si el club la ha reabierto mientras tanto, no se toca nada.
            if (await squad.ExecuteDeleteAsync(cancellationToken) == 0)
            {
                await transaction.RollbackAsync(cancellationToken);
                return null;
            }

            await transaction.CommitAsync(cancellationToken);
            return files;
        });

    // Los archivos de los vídeos solo los puede borrar el servicio de vídeo (DeleteClosedSquadVideos): hasta que los quite, la
    // plantilla espera.
    private async Task<bool> HasVideoFilesAsync(Guid squadId, CancellationToken cancellationToken) =>
        await db.MatchVideos.AnyAsync(v => v.SquadId == squadId && v.DeletedAt == null, cancellationToken)
        || await db.VideoUploads.AnyAsync(u => u.SquadId == squadId, cancellationToken);

    // Lo que apunta a las fichas de sus jugadores sin cascada: sugerencias de las crónicas, posibles lesiones, asistencia y
    // convocatorias (también las de otra plantilla del club en las que entrara alguno) y los jugadores a prueba que subieron.
    private async Task EraseSquadPlayersLinksAsync(Guid squadId, CancellationToken cancellationToken)
    {
        var players = SquadPlayers(squadId);
        var trials = db.TrialPlayers.Where(t => t.SquadId == squadId).Select(t => t.Id);

        await db.PerformanceSuggestions.Where(s => s.SquadId == squadId || players.Contains(s.SquadPlayerId))
            .ExecuteDeleteAsync(cancellationToken);
        await db.Set<InjuryProposal>().Where(p => p.SquadId == squadId || players.Contains(p.SquadPlayerId))
            .ExecuteDeleteAsync(cancellationToken);
        await db.Set<TrainingAttendance>()
            .Where(a => (a.SquadPlayerId != null && players.Contains(a.SquadPlayerId.Value))
                || (a.TrialPlayerId != null && trials.Contains(a.TrialPlayerId.Value)))
            .ExecuteDeleteAsync(cancellationToken);
        await db.Set<CallUpEntry>().Where(e => players.Contains(e.SquadPlayerId)).ExecuteDeleteAsync(cancellationToken);
        await db.TrialPlayers.Where(t => t.PromotedSquadPlayerId != null && players.Contains(t.PromotedSquadPlayerId.Value))
            .ExecuteUpdateAsync(set => set.SetProperty(t => t.PromotedSquadPlayerId, (Guid?)null), cancellationToken);
    }

    // Sus lesiones con sus documentos. Si una recaída o su continuación se anotó en otra temporada, aquella se queda como una
    // lesión más (sin enlace), como al borrar una lesión a mano.
    private async Task EraseInjuriesAsync(Guid squadId, CancellationToken cancellationToken)
    {
        var injuries = Injuries(squadId).Select(i => i.Id);
        var sessions = db.TrainingSessions.Where(s => s.SquadId == squadId).Select(s => s.Id);

        await db.PlayerInjuries.Where(i => i.RelapseOfInjuryId != null && injuries.Contains(i.RelapseOfInjuryId.Value))
            .ExecuteUpdateAsync(set => set.SetProperty(i => i.RelapseOfInjuryId, (Guid?)null), cancellationToken);
        await db.PlayerInjuries.Where(i => i.ContinuesInjuryId != null && injuries.Contains(i.ContinuesInjuryId.Value))
            .ExecuteUpdateAsync(set => set.SetProperty(i => i.ContinuesInjuryId, (Guid?)null), cancellationToken);
        await db.PlayerInjuries.Where(i => i.TrainingSessionId != null && sessions.Contains(i.TrainingSessionId.Value))
            .ExecuteUpdateAsync(set => set.SetProperty(i => i.TrainingSessionId, (Guid?)null), cancellationToken);

        await Documents(squadId).ExecuteDeleteAsync(cancellationToken);
        await Injuries(squadId).ExecuteDeleteAsync(cancellationToken);
    }

    // Entrenamientos (con su asistencia y sus bloques), convocatorias y jugadores a prueba. Sus ejercicios se van con la
    // plantilla; las copias que haya en sesiones de otros se quedan enteras y sin enlace.
    private async Task EraseTrainingsAsync(Guid squadId, CancellationToken cancellationToken)
    {
        var exercises = db.Exercises.Where(e => e.SquadId == squadId).Select(e => e.Id);
        await db.Set<TrainingItem>().Where(i => i.ExerciseId != null && exercises.Contains(i.ExerciseId.Value))
            .ExecuteUpdateAsync(set => set.SetProperty(i => i.ExerciseId, (Guid?)null), cancellationToken);
        await db.Set<PlannedSessionItem>().Where(i => i.ExerciseId != null && exercises.Contains(i.ExerciseId.Value))
            .ExecuteUpdateAsync(set => set.SetProperty(i => i.ExerciseId, (Guid?)null), cancellationToken);

        await db.TrainingSessions.Where(s => s.SquadId == squadId).ExecuteDeleteAsync(cancellationToken);
        await db.MatchCallUps.Where(c => c.SquadId == squadId).ExecuteDeleteAsync(cancellationToken);
        await db.TrialPlayers.Where(t => t.SquadId == squadId).ExecuteDeleteAsync(cancellationToken);
    }

    private IQueryable<Guid> SquadPlayers(Guid squadId) => db.SquadPlayers.Where(p => p.SquadId == squadId).Select(p => p.Id);

    private IQueryable<PlayerInjury> Injuries(Guid squadId)
    {
        var players = SquadPlayers(squadId);
        return db.PlayerInjuries.Where(i => i.SquadId == squadId || players.Contains(i.SquadPlayerId));
    }

    private IQueryable<InjuryDocument> Documents(Guid squadId)
    {
        var injuries = Injuries(squadId).Select(i => i.Id);
        return db.InjuryDocuments.Where(d => d.SquadId == squadId || injuries.Contains(d.InjuryId));
    }
}
