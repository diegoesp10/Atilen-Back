using Atilen.Application.Privacy.Export;
using Atilen.Domain.Clubs;
using Microsoft.EntityFrameworkCore;

namespace Atilen.Infrastructure.Privacy;

// El perfil y lo de las plantillas: en qué plantillas está (el jugador o el técnico), las lesiones del jugador, las
// titulaciones del técnico, los nombramientos y los equipos del club.
internal sealed partial class PersonalDataReports
{
    private sealed record ProfileSection(ExportedPlayer? Player, ExportedCoach? Coach, ExportedClub? Club, DateTimeOffset? VerifiedAt);

    private async Task<ProfileSection> ProfileAsync(PersonalDataSubject subject, List<PersonalFile> files, CancellationToken cancellationToken)
    {
        if (subject.PlayerId is { } playerId
            && await db.Players.AsNoTracking().FirstOrDefaultAsync(p => p.Id == playerId, cancellationToken) is { } player)
        {
            var photo = Photo(player.PhotoKey, files);
            return new ProfileSection(
                new ExportedPlayer(player.DisplayName, player.Position.ToString(), player.BirthDate, player.PublicProfile, photo),
                null, null, player.VerifiedAt);
        }

        if (subject.CoachId is { } coachId
            && await db.Coaches.AsNoTracking().FirstOrDefaultAsync(c => c.Id == coachId, cancellationToken) is { } coach)
            return new ProfileSection(null, new ExportedCoach(coach.DisplayName, Photo(coach.PhotoKey, files)), null, coach.VerifiedAt);

        if (subject.ClubId is { } clubId
            && await db.Clubs.AsNoTracking().FirstOrDefaultAsync(c => c.Id == clubId, cancellationToken) is { } club)
            return new ProfileSection(null, null, new ExportedClub(
                club.Name,
                club.Community?.ToString(),
                SocialLinksOf(club.SocialLinks),
                club.SheetPassPriceCents,
                club.VideoPassPriceCents), club.VerifiedAt);

        return new ProfileSection(null, null, null, null);
    }

    private static string? Photo(string? photoKey, List<PersonalFile> files)
    {
        if (photoKey is null) return null;

        var path = PersonalDataPaths.Photo(photoKey);
        files.Add(new PersonalFile(path, PersonalFileSource.Photo, photoKey));
        return path;
    }

    private static Dictionary<string, string> SocialLinksOf(ClubSocialLinks links) =>
        new (string Network, string? Url)[]
            {
                ("website", links.Website),
                ("instagram", links.Instagram),
                ("x", links.X),
                ("facebook", links.Facebook),
                ("tiktok", links.TikTok),
                ("youtube", links.YouTube),
            }
            .Where(l => l.Url is not null)
            .ToDictionary(l => l.Network, l => l.Url!);

    private async Task<List<Func<PersonalDataLabels, ExportedSquad>>> SquadsAsync(
        PersonalDataSubject subject, PersonalDataLabels labels, CancellationToken cancellationToken)
    {
        if (subject.PlayerId is { } playerId)
        {
            var rows = await db.SquadPlayers.AsNoTracking()
                .Where(p => p.PlayerId == playerId)
                .Join(db.Squads, p => p.SquadId, s => s.Id, (p, s) => new { Player = p, s.TeamId, s.SeasonId })
                .ToListAsync(cancellationToken);
            labels.AddTeams(rows.Select(r => r.TeamId));
            labels.AddSeasons(rows.Select(r => r.SeasonId));
            return rows
                .OrderByDescending(r => r.Player.AddedAt)
                .Select(r => (Func<PersonalDataLabels, ExportedSquad>)(l => new ExportedSquad(
                    l.ClubOfTeam(r.TeamId), l.Team(r.TeamId), l.Season(r.SeasonId), "Player",
                    r.Player.FullName, r.Player.ShirtNumber, r.Player.Status.ToString(), r.Player.AddedAt, r.Player.LeftAt)))
                .ToList();
        }

        if (subject.CoachId is { } coachId)
        {
            var rows = await db.SquadStaff.AsNoTracking()
                .Where(s => s.CoachId == coachId)
                .Join(db.Squads, st => st.SquadId, s => s.Id, (st, s) => new { Staff = st, s.TeamId, s.SeasonId })
                .ToListAsync(cancellationToken);
            labels.AddTeams(rows.Select(r => r.TeamId));
            labels.AddSeasons(rows.Select(r => r.SeasonId));
            return rows
                .OrderByDescending(r => r.Staff.JoinedAt)
                .Select(r => (Func<PersonalDataLabels, ExportedSquad>)(l => new ExportedSquad(
                    l.ClubOfTeam(r.TeamId), l.Team(r.TeamId), l.Season(r.SeasonId), r.Staff.Role.ToString(),
                    null, null, null, r.Staff.JoinedAt, r.Staff.LeftAt)))
                .ToList();
        }

        return [];
    }

    // Las lesiones que su club ha apuntado del jugador, con sus pruebas e informes, que él ya puede abrir en Atilen.
    private async Task<List<Func<PersonalDataLabels, ExportedInjury>>> InjuriesAsync(
        PersonalDataSubject subject, PersonalDataLabels labels, List<PersonalFile> files, CancellationToken cancellationToken)
    {
        if (subject.PlayerId is not { } playerId) return [];

        var squadPlayers = await db.SquadPlayers.AsNoTracking()
            .Where(p => p.PlayerId == playerId)
            .Join(db.Squads, p => p.SquadId, s => s.Id, (p, s) => new { p.Id, s.TeamId, s.SeasonId })
            .ToDictionaryAsync(p => p.Id, cancellationToken);
        if (squadPlayers.Count == 0) return [];

        var squadPlayerIds = squadPlayers.Keys.ToList();
        var injuries = await db.PlayerInjuries.AsNoTracking()
            .Include(i => i.TypeDefinition)
            .Include(i => i.Site)
            .Where(i => squadPlayerIds.Contains(i.SquadPlayerId))
            .OrderByDescending(i => i.StartedOn)
            .ToListAsync(cancellationToken);

        var injuryIds = injuries.Select(i => i.Id).ToList();
        var documents = (await db.InjuryDocuments.AsNoTracking()
                .Where(d => injuryIds.Contains(d.InjuryId))
                .OrderBy(d => d.UploadedAt)
                .ToListAsync(cancellationToken))
            .ToLookup(d => d.InjuryId);

        labels.AddTeams(squadPlayers.Values.Select(p => p.TeamId));
        labels.AddSeasons(squadPlayers.Values.Select(p => p.SeasonId));

        var result = new List<Func<PersonalDataLabels, ExportedInjury>>();
        foreach (var injury in injuries)
        {
            var exported = documents[injury.Id].Select(d =>
            {
                var path = PersonalDataPaths.InjuryDocument(files.Count + 1, d.FileName);
                files.Add(new PersonalFile(path, PersonalFileSource.InjuryDocument, d.StorageKey));
                return new ExportedDocument(d.Kind.ToString(), d.FileName, d.SizeBytes, d.Note, d.UploadedAt, path);
            }).ToList();

            var squad = squadPlayers[injury.SquadPlayerId];
            result.Add(l => new ExportedInjury(
                l.Team(squad.TeamId), l.Season(squad.SeasonId),
                injury.TypeDefinition?.Label ?? injury.Type, injury.Site?.Label, injury.Side?.ToString(), injury.Grade?.ToString(),
                injury.Mechanism?.ToString(), injury.Reason, injury.OccasionLabel,
                injury.StartedOn, injury.ExpectedReturnOn, injury.ReturnedOn, exported));
        }

        return result;
    }

    private async Task<List<ExportedQualification>> QualificationsAsync(
        PersonalDataSubject subject, List<PersonalFile> files, CancellationToken cancellationToken)
    {
        if (subject.CoachId is not { } coachId) return [];

        var qualifications = await db.CoachQualifications.AsNoTracking()
            .Where(q => q.CoachId == coachId)
            .OrderBy(q => q.CreatedAt)
            .ToListAsync(cancellationToken);

        return qualifications.Select(q =>
        {
            ExportedDocument? document = null;
            if (q.Document is { } stored)
            {
                var path = PersonalDataPaths.QualificationDocument(files.Count + 1, stored.FileName);
                files.Add(new PersonalFile(path, PersonalFileSource.QualificationDocument, stored.StorageKey));
                document = new ExportedDocument("Qualification", stored.FileName, stored.SizeBytes, null, stored.UploadedAt, path);
            }

            return new ExportedQualification(
                q.Kind.ToString(), q.Title, q.Institution, q.StartYear, q.EndYear, q.InProgress, q.Details,
                q.IsPublic, q.ShowsDocument, document);
        }).ToList();
    }

    // Al técnico, los nombramientos que le han dado; al club, los que ha dado.
    private async Task<List<Func<PersonalDataLabels, ExportedAppointment>>> AppointmentsAsync(
        PersonalDataSubject subject, PersonalDataLabels labels, CancellationToken cancellationToken)
    {
        var appointments = db.CoachAppointments.AsNoTracking();
        appointments = subject switch
        {
            { CoachId: { } coachId } => appointments.Where(a => a.CoachId == coachId),
            { ClubId: { } clubId } => appointments.Where(a => a.ClubId == clubId),
            _ => appointments.Where(_ => false),
        };

        var rows = await appointments.OrderByDescending(a => a.CreatedAt).ToListAsync(cancellationToken);
        labels.AddClubs(rows.Select(a => a.ClubId));
        labels.AddTeams(rows.Select(a => a.TeamId));
        labels.AddSeasons(rows.Select(a => a.SeasonId));
        return rows
            .Select(a => (Func<PersonalDataLabels, ExportedAppointment>)(l => new ExportedAppointment(
                l.Club(a.ClubId), l.Team(a.TeamId), l.Season(a.SeasonId), a.CoachName, a.Email, a.Role.ToString(),
                a.ValidFrom, a.ValidUntil, a.CreatedAt, a.RedeemedAt, a.RevokedAt)))
            .ToList();
    }

    private async Task<List<Func<PersonalDataLabels, ExportedClubTeam>>> ClubTeamsAsync(
        PersonalDataSubject subject, PersonalDataLabels labels, CancellationToken cancellationToken)
    {
        if (subject.ClubId is not { } clubId) return [];

        var teams = await db.ClubTeams.AsNoTracking()
            .Where(t => t.ClubId == clubId)
            .OrderBy(t => t.AddedAt)
            .ToListAsync(cancellationToken);
        labels.AddTeams(teams.Select(t => t.TeamId));
        return teams
            .Select(t => (Func<PersonalDataLabels, ExportedClubTeam>)(l => new ExportedClubTeam(l.Team(t.TeamId), t.StoragePacks, t.AddedAt)))
            .ToList();
    }
}
