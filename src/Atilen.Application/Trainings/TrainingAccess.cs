using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Common;
using Atilen.Application.Squads.Injuries;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Squads;
using Atilen.Domain.Trainings;

namespace Atilen.Application.Trainings;

// Quién ve y quién toca los entrenamientos: lo ven el club, el cuerpo técnico, los jugadores vinculados y el
// administrador; lo preparan el club y el cuerpo técnico vigente.
internal static class TrainingAccess
{
    public static async Task<Squad> SquadForViewerAsync(ISquadStore squads, IClubStore clubs, ICurrentUser currentUser, Guid squadId, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthenticatedException();

        var squad = await squads.GetByIdAsync(squadId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.SquadNotFound, squadId);

        if (!await SquadAccess.IsInsiderAsync(squad, currentUser, clock, clubs, cancellationToken))
            throw new ForbiddenException(ErrorCode.SquadPrivate);

        return squad;
    }

    public static async Task<TrainingSession> SessionOfAsync(Squad squad, Guid sessionId, ITrainingStore trainings, CancellationToken cancellationToken)
    {
        var session = await trainings.GetByIdAsync(sessionId, cancellationToken);
        if (session is null || session.SquadId != squad.Id)
            throw new NotFoundException(ErrorCode.TrainingNotFound, sessionId);
        return session;
    }

    public static Guid? ViewerEntry(Squad squad, ICurrentUser user) =>
        user.PlayerId is { } playerId ? squad.PlayerEntryOf(playerId)?.Id : null;

    // Preparar la agenda (sesiones, ejercicios, asistencia, convocatorias) es solo del cuerpo técnico vigente.
    public static Task<bool> CanEditAsync(Squad squad, ICurrentUser user, TimeProvider clock, IClubStore clubs, CancellationToken cancellationToken) =>
        Task.FromResult(SquadAccess.IsStaff(squad, user, clock));

    // Ver lo que ve el cuerpo técnico (borradores, motivos de las faltas, quién ha visto la convocatoria): él y el club del
    // equipo, que lo consulta sin poder cambiarlo.
    public static Task<bool> SeesAllAsync(Squad squad, ICurrentUser user, TimeProvider clock, IClubStore clubs, CancellationToken cancellationToken) =>
        SquadAccess.IsManagerAsync(squad, user, clock, clubs, cancellationToken);

    // El enlace a la biblioteca solo vale para ejercicios de esta plantilla: un id de otra se descarta y el ejercicio se
    // queda como copia suelta (con su nombre, tipo y duración), igual que cuando se borra el de la biblioteca.
    public static async Task<IReadOnlyList<TrainingItemDraft>> DraftsAsync(
        IReadOnlyList<TrainingItemInput> items, Guid squadId, IExerciseStore exercises, CancellationToken cancellationToken)
    {
        var own = items.Any(i => i.ExerciseId is not null)
            ? (await exercises.GetBySquadAsync(squadId, cancellationToken)).Select(e => e.Id).ToHashSet()
            : [];
        return items
            .Select(i => new TrainingItemDraft(i.ExerciseId is { } id && own.Contains(id) ? id : null, i.Name, i.Type, i.DurationMinutes, i.Notes, TrainingGroups.From(i.Positions)))
            .ToList();
    }

    public static async Task<TrainingSessionDto> DetailAsync(
        TrainingSession session, Squad squad, ICurrentUser user, TimeProvider clock, IClubStore clubs, ITrialPlayerStore trials, IInjuryStore injuries,
        CancellationToken cancellationToken)
    {
        var trialMap = session.Attendance.Any(a => a.IsTrial)
            ? (await trials.GetBySquadAsync(squad.Id, cancellationToken)).ToDictionary(t => t.Id)
            : new Dictionary<Guid, TrialPlayer>();
        var injuryView = await InjuryView.LoadAsync(squad, user, clock, clubs, injuries, cancellationToken);
        return TrainingMapper.ToDto(session, squad, trialMap, await CanEditAsync(squad, user, clock, clubs, cancellationToken), ViewerEntry(squad, user), clock.GetUtcNow(), injuryView,
            await SeesAllAsync(squad, user, clock, clubs, cancellationToken));
    }

    // Un lesionado ese día no entrena: ni se le pasa lista ni puede avisar de que falta.
    public static async Task EnsureNotInjuredAsync(Squad squad, TrainingSession session, IEnumerable<Guid> squadPlayerIds, IInjuryStore injuries, CancellationToken cancellationToken)
    {
        var ids = squadPlayerIds.ToList();
        if (ids.Count == 0) return;
        var calendar = new InjuryCalendar(await injuries.GetBySquadAsync(squad.Id, cancellationToken));
        var day = TrainingMapper.DayOf(session);
        foreach (var id in ids)
            if (calendar.On(id, day, session.Id) is not null)
                throw new DomainException(ErrorCode.TrainingPlayerInjured, squad.Players.FirstOrDefault(p => p.Id == id)?.FullName ?? "El jugador");
    }
}
