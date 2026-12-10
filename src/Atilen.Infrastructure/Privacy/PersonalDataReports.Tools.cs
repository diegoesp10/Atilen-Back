using Atilen.Application.Privacy.Export;
using Microsoft.EntityFrameworkCore;

namespace Atilen.Infrastructure.Privacy;

// Las herramientas propias: el seguimiento, la biblioteca y la planificación del técnico, las jugadas destacadas y los
// vídeos de partido subidos. De los vídeos, solo la lista.
internal sealed partial class PersonalDataReports
{
    private sealed record ToolsSection(
        List<Func<PersonalDataLabels, ExportedFollow>> Follows,
        List<ExportedExercise> Exercises,
        List<ExportedPlannedSession> PlannedSessions,
        List<Func<PersonalDataLabels, ExportedHighlight>> Highlights,
        List<Func<PersonalDataLabels, ExportedVideo>> Videos);

    private async Task<ToolsSection> ToolsAsync(PersonalDataSubject subject, PersonalDataLabels labels, CancellationToken cancellationToken) => new(
        await FollowsAsync(subject, labels, cancellationToken),
        await ExercisesAsync(subject, cancellationToken),
        await PlannedSessionsAsync(subject, cancellationToken),
        await HighlightsAsync(subject, labels, cancellationToken),
        await VideosAsync(subject, labels, cancellationToken));

    private async Task<List<Func<PersonalDataLabels, ExportedFollow>>> FollowsAsync(
        PersonalDataSubject subject, PersonalDataLabels labels, CancellationToken cancellationToken)
    {
        var follows = db.Follows.AsNoTracking();
        follows = subject switch
        {
            { PlayerId: { } playerId } => follows.Where(f => f.PlayerId == playerId),
            { CoachId: { } coachId } => follows.Where(f => f.CoachId == coachId),
            _ => follows.Where(_ => false),
        };

        var rows = await follows.OrderBy(f => f.CreatedAt).ToListAsync(cancellationToken);
        labels.AddTeams(rows.Select(f => f.TeamId));
        labels.AddRosterEntries(rows.Where(f => f.RosterEntryId is not null).Select(f => f.RosterEntryId!.Value));
        return rows
            .Select(f => (Func<PersonalDataLabels, ExportedFollow>)(l => new ExportedFollow(
                f.Kind.ToString(), l.Team(f.TeamId), l.RosterEntry(f.RosterEntryId), f.Note, f.CreatedAt)))
            .ToList();
    }

    private async Task<List<ExportedExercise>> ExercisesAsync(PersonalDataSubject subject, CancellationToken cancellationToken)
    {
        if (subject.CoachId is not { } coachId) return [];

        return (await db.Exercises.AsNoTracking()
                .Where(e => e.CoachId == coachId)
                .OrderBy(e => e.Name)
                .ToListAsync(cancellationToken))
            .Select(e => new ExportedExercise(e.Name, e.Type.ToString(), e.DurationMinutes, e.Description, e.Material, e.CreatedAt, e.UpdatedAt))
            .ToList();
    }

    private async Task<List<ExportedPlannedSession>> PlannedSessionsAsync(PersonalDataSubject subject, CancellationToken cancellationToken)
    {
        if (subject.CoachId is not { } coachId) return [];

        return (await db.PlannedSessions.AsNoTracking()
                .Include(s => s.Items)
                .Where(s => s.CoachId == coachId)
                .OrderBy(s => s.StartsAt)
                .ToListAsync(cancellationToken))
            .Select(s => new ExportedPlannedSession(
                s.Kind.ToString(), s.Title, s.StartsAt, s.DurationMinutes, s.Location, s.Notes,
                s.Items.OrderBy(i => i.Order).Select(i => i.Name).ToList()))
            .ToList();
    }

    private async Task<List<Func<PersonalDataLabels, ExportedHighlight>>> HighlightsAsync(
        PersonalDataSubject subject, PersonalDataLabels labels, CancellationToken cancellationToken)
    {
        var rows = await db.Highlights.AsNoTracking()
            .Where(h => h.OwnerUserId == subject.UserId)
            .Join(db.HighlightClips, h => h.ClipId, c => c.Id, (h, c) => new { Highlight = h, c.MatchId, c.StartSeconds, c.EndSeconds })
            .OrderByDescending(r => r.Highlight.CreatedAt)
            .ToListAsync(cancellationToken);
        labels.AddMatches(rows.Select(r => r.MatchId));
        return rows
            .Select(r => (Func<PersonalDataLabels, ExportedHighlight>)(l => new ExportedHighlight(
                r.Highlight.Title, l.Match(r.MatchId), r.StartSeconds, r.EndSeconds, r.Highlight.Kind.ToString(),
                r.Highlight.Origin.ToString(), r.Highlight.SentByName, r.Highlight.CreatedAt)))
            .ToList();
    }

    private async Task<List<Func<PersonalDataLabels, ExportedVideo>>> VideosAsync(
        PersonalDataSubject subject, PersonalDataLabels labels, CancellationToken cancellationToken)
    {
        var videos = db.MatchVideos.AsNoTracking();
        videos = subject switch
        {
            { CoachId: { } coachId } => videos.Where(v => v.UploadedByCoachId == coachId),
            { ClubId: { } clubId } => videos.Where(v => v.UploadedByClubId == clubId),
            _ => videos.Where(_ => false),
        };

        var rows = await videos.OrderByDescending(v => v.UploadedAt).ToListAsync(cancellationToken);
        labels.AddMatches(rows.Select(v => v.MatchId));
        return rows
            .Select(v => (Func<PersonalDataLabels, ExportedVideo>)(l => new ExportedVideo(
                l.Match(v.MatchId), v.Title, v.FileName, v.SizeBytes, v.Status.ToString(), v.UploadedAt, v.DeletedAt)))
            .ToList();
    }
}
