using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Videos;
using Atilen.Application.Common;
using Atilen.Domain.Alerts;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Highlights;
using Atilen.Domain.Matches;
using Atilen.Domain.Players;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;

namespace Atilen.Application.Highlights;

internal static class HighlightOwners
{
    // Las jugadas son de técnicos y jugadores; el club y el administrador no tienen biblioteca.
    public static HighlightOwner Current(ICurrentUser user)
    {
        if (!user.IsAuthenticated || user.UserId is not { } userId)
            throw new UnauthenticatedException();

        return user switch
        {
            { IsAdmin: true } => throw new ForbiddenException(ErrorCode.HighlightOwnerInvalid),
            { CoachId: { } coachId } => HighlightOwner.Coach(userId, coachId),
            { PlayerId: { } playerId } => HighlightOwner.Player(userId, playerId),
            _ => throw new ForbiddenException(ErrorCode.HighlightOwnerInvalid),
        };
    }

    public static async Task<Highlight> OwnedAsync(IHighlightStore highlights, Guid id, ICurrentUser user, CancellationToken cancellationToken)
    {
        var owner = Current(user);
        var highlight = await highlights.GetByIdAsync(id, cancellationToken);
        // De otra cuenta, como si no existiera: no se dice qué jugadas tienen los demás.
        if (highlight is null || !highlight.IsOwnedBy(owner.UserId))
            throw new NotFoundException(ErrorCode.HighlightNotFound, id);
        return highlight;
    }

    // Para verla: su dueña o, en las de un jugador, el club del equipo del vídeo (sale de su propio vídeo). A cualquier otro,
    // como si no existiera.
    public static async Task<Highlight> ViewableAsync(
        IHighlightStore highlights, IHighlightClipStore clips, IClubStore clubs, Guid id, ICurrentUser user, CancellationToken cancellationToken)
    {
        if (user.ClubId is null) return await OwnedAsync(highlights, id, user, cancellationToken);

        var club = await Resolvers.CurrentClubAsync(user, clubs, cancellationToken);
        var highlight = await highlights.GetByIdAsync(id, cancellationToken);
        var clip = highlight?.OwnerPlayerId is null ? null : await clips.GetByIdAsync(highlight.ClipId, cancellationToken);
        if (clip is null || club.Teams.All(t => t.TeamId != clip.TeamId))
            throw new NotFoundException(ErrorCode.HighlightNotFound, id);
        return highlight!;
    }
}

// Los protagonistas que se pueden poner: fichas en activo de la plantilla del vídeo (los «De baja» quedan fuera de todo lo
// nuevo). Al jugador solo le sale él mismo.
internal static class HighlightProtagonists
{
    public static IReadOnlyList<Guid> For(Squad squad, ICurrentUser user, IReadOnlyCollection<Guid> requested)
    {
        if (user.PlayerId is { } playerId)
            return squad.PlayerEntryOf(playerId) is { } me ? [me.Id] : [];

        var active = squad.ActivePlayers.Select(p => p.Id).ToHashSet();
        var ids = requested.Where(id => id != Guid.Empty).Distinct().ToList();
        if (ids.Any(id => !active.Contains(id)))
            throw new DomainException(ErrorCode.HighlightPlayerNotInSquad);
        return ids;
    }
}

// Cuando ya nadie usa un recorte (ninguna cuenta lo tiene ni va adjunto a una nota a un árbitro), se borra con su archivo
// (si el almacén falla, el archivo queda como sobrante para la revisión del administrador, y el trabajo de recortes vuelve
// a intentarlo con los que queden).
internal static class HighlightClipRelease
{
    // Uno que se está recortando no se toca: lo recoge después el trabajo de recortes, cuando ya no lo use nadie.
    public static async Task<bool> ReleaseIfUnusedAsync(HighlightClip clip, IHighlightClipStore clips, CancellationToken cancellationToken)
    {
        if (clip.Status == HighlightClipStatus.Rendering || await clips.IsInUseAsync(clip.Id, cancellationToken)) return false;
        clips.Remove(clip);
        return true;
    }

    public static async Task DeleteFileAsync(IVideoStorage storage, string? storageKey)
    {
        if (storageKey is null) return;
        try
        {
            await storage.DeleteAsync(storageKey, CancellationToken.None);
        }
        catch (Exception)
        {
            // Lo encuentra la revisión del almacén.
        }
    }
}

// Mandar una jugada a jugadores de la plantilla: a cada uno con cuenta le llega su propia copia (el mismo recorte) en «Mis
// jugadas», con un aviso; la cubre su club mientras le queden plazas y, si no, su licencia. Se salta a quien ya la tiene o
// no tiene sitio.
internal sealed class HighlightSending(
    IHighlightStore highlights, IPlayerStore players, IAlertStore alerts, ITeamStore teams, IMatchStore matches, HighlightAllowances allowances)
{
    public async Task<HighlightSendResultDto> SendAsync(
        Highlight source, HighlightClip clip, Squad squad, Club club, IReadOnlyCollection<Guid> squadPlayerIds, HighlightSender sender,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        var chosen = squad.ActivePlayers.Where(p => squadPlayerIds.Contains(p.Id)).ToList();
        if (chosen.Count == 0)
            throw new DomainException(ErrorCode.HighlightPlayerNotInSquad);

        var accounts = (await players.GetByIdsAsync(chosen.Select(p => p.PlayerId).OfType<Guid>().Distinct().ToList(), cancellationToken))
            .ToDictionary(p => p.Id);
        var holders = (await highlights.GetByClipAsync(clip.Id, cancellationToken)).Select(h => h.OwnerUserId).ToHashSet();
        var room = await allowances.ForAsync(accounts.Values.Select(a => HighlightOwner.Player(a.UserId, a.Id)).ToList(), club, cancellationToken);
        var fixture = await FixtureAsync(clip.MatchId, cancellationToken);
        var protagonists = source.Players.Select(p => p.SquadPlayerId).ToList();

        var sent = new List<string>();
        var skipped = new List<string>();
        foreach (var entry in chosen.OrderBy(p => p.FullName, StringComparer.CurrentCulture))
        {
            if (entry.PlayerId is not { } playerId || !accounts.TryGetValue(playerId, out var account) || holders.Contains(account.UserId)
                || !room[account.UserId].CanSave)
            {
                skipped.Add(entry.FullName);
                continue;
            }

            var copy = Highlight.Save(clip.Id, HighlightOwner.Player(account.UserId, account.Id), source.Title, source.Kind,
                HighlightOrigin.Sent, protagonists, room[account.UserId].NextCover, now, sender);
            highlights.Add(copy);
            holders.Add(account.UserId);
            alerts.Add(Alert.ForPlayer(account.Id, AlertKind.HighlightReceived, $"highlight:{copy.Id}", "Te han mandado una jugada",
                $"{sender.Name} te ha mandado «{source.Title}», del {fixture}. Ya la tienes en «Mis jugadas».", "/mis-jugadas", null, now));
            sent.Add(entry.FullName);
        }

        if (sent.Count == 0)
            throw new ConflictException(ErrorCode.HighlightNoRecipients);
        return new HighlightSendResultDto(sent, skipped);
    }

    private async Task<string> FixtureAsync(Guid matchId, CancellationToken cancellationToken)
    {
        var match = await matches.GetByIdAsync(matchId, cancellationToken);
        if (match is null) return "partido";
        var names = (await teams.GetByIdsAsync([match.HomeTeamId, match.AwayTeamId], cancellationToken)).ToDictionary(t => t.Id, t => t.Name);
        return $"{names.GetValueOrDefault(match.HomeTeamId, "Local")} vs {names.GetValueOrDefault(match.AwayTeamId, "Visitante")}";
    }
}
