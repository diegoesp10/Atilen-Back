using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Abstractions.Videos;
using Atilen.Application.Common;
using Atilen.Domain.Clubs;
using Atilen.Domain.Highlights;
using Atilen.Domain.Teams;
using Atilen.Domain.Videos;

namespace Atilen.Application.Videos;

// Comprueba con el almacén (Cloudflare R2) lo que ocupa de verdad cada equipo del club: lista la carpeta de sus vídeos y
// la cruza con la base. Solo la cuenta del club; no enseña las claves del almacén.
public sealed record CheckClubStorageCommand : ICommand<ClubStorageCheckDto>;

internal sealed class CheckClubStorageHandler(
    ICurrentUser currentUser,
    IClubStore clubs,
    ITeamStore teams,
    IMatchVideoStore videos,
    IVideoUploadStore uploads,
    IHighlightClipStore clips,
    IVideoStorage storage,
    TimeProvider clock) : ICommandHandler<CheckClubStorageCommand, ClubStorageCheckDto>
{
    public async Task<ClubStorageCheckDto> Handle(CheckClubStorageCommand command, CancellationToken cancellationToken)
    {
        var club = await Resolvers.CurrentClubAsync(currentUser, clubs, cancellationToken);
        var teamIds = ClubVideoSpace.TeamIds(club);
        var list = await videos.GetByTeamsAsync(teamIds, cancellationToken);
        var teamMap = (await teams.GetByIdsAsync(teamIds, cancellationToken)).ToDictionary(t => t.Id);
        string TeamName(Guid id) => teamMap.TryGetValue(id, out var team) ? team.Name : "Equipo";

        // Las carpetas donde están los archivos de sus vídeos (una por club; más si cambió de nombre).
        var folders = list
            .Select(v => v.StorageKey.LastIndexOf('/') is var slash and > 0 ? v.StorageKey[..slash] : null)
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var files = new Dictionary<string, StoredVideoObject>(StringComparer.Ordinal);
        foreach (var folder in folders)
            await foreach (var file in storage.ListFolderAsync(folder, cancellationToken))
                files[file.Key] = file;

        var known = await AdminVideoStorage.KnownKeysAsync(list, uploads, clips, cancellationToken);
        var now = clock.GetUtcNow();
        var missing = new List<ClubStorageCheckIssueDto>();
        var mismatch = new List<ClubStorageCheckIssueDto>();
        var storedByTeam = new Dictionary<Guid, long>();
        foreach (var video in list.OrderByDescending(v => v.UploadedAt))
        {
            if (!files.TryGetValue(video.StorageKey, out var file))
            {
                missing.Add(new ClubStorageCheckIssueDto(video.Id, video.Title, TeamName(video.TeamId), video.SizeBytes, null));
                continue;
            }
            storedByTeam[video.TeamId] = storedByTeam.GetValueOrDefault(video.TeamId) + file.SizeBytes;
            if (file.SizeBytes != video.SizeBytes)
                mismatch.Add(new ClubStorageCheckIssueDto(video.Id, video.Title, TeamName(video.TeamId), video.SizeBytes, file.SizeBytes));
        }
        var extras = files.Values.Where(f => !known.Contains(f.Key) && AdminVideoStorage.OldEnough(f, now)).ToList();

        var teamRows = teamIds
            .Select(id => new ClubStorageCheckTeamDto(id, TeamName(id), list.Where(v => v.TeamId == id).Sum(v => v.SizeBytes), storedByTeam.GetValueOrDefault(id)))
            .OrderByDescending(t => t.StoredBytes).ThenBy(t => t.TeamName, StringComparer.CurrentCulture)
            .ToList();
        return new ClubStorageCheckDto(
            storage.Info.Provider, list.Count, list.Count - missing.Count - mismatch.Count, storedByTeam.Values.Sum(), teamRows, missing, mismatch,
            extras.Count, extras.Sum(f => f.SizeBytes), now);
    }
}
