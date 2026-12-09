using System.Security.Cryptography;
using System.Text;
using Atilen.Application.Abstractions.Email;
using Atilen.Application.Federations;
using Atilen.Application.Matches;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Matches;
using Atilen.Domain.Reschedules;
using Atilen.Domain.Teams;

namespace Atilen.Application.Reschedules;

// Lo que se ve del cambio de horario de un partido, con lo que quien mira puede hacer ahora.
internal sealed class RescheduleView(
    RescheduleAccess access, FederationDirectory federations, IMatchRescheduleStore reschedules, ITeamStore teams,
    IEmailOutbox outbox, TimeProvider clock)
{
    private const int PastShown = 10;

    public async Task<MatchRescheduleViewDto> BuildAsync(Match match, Guid? viewerTeam, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var all = await reschedules.GetByMatchAsync(match.Id, cancellationToken);
        var teamMap = (await teams.GetByIdsAsync([match.HomeTeamId, match.AwayTeamId], cancellationToken)).ToDictionary(t => t.Id);
        var federation = await federations.ForMatchAsync(match, cancellationToken);
        var licensed = viewerTeam is { } mine && await access.IsLicensedAsync(mine, cancellationToken);

        var active = all.FirstOrDefault(r => IsOpenNow(r, match, now));
        var past = all.Where(r => r != active).Take(PastShown).ToList();

        string? cannotCode = null;
        if (viewerTeam is null) cannotCode = ErrorCode.RescheduleNotAllowed;
        else if (active is not null) cannotCode = null;
        else if (!licensed) cannotCode = ErrorCode.RescheduleLicenseRequired;
        else if (!MatchReschedule.CanBeRequested(match, now)) cannotCode = ErrorCode.RescheduleMatchNotUpcoming;
        else if (!await access.IsLicensedAsync(match.OpponentOf(viewerTeam.Value), cancellationToken)) cannotCode = ErrorCode.RescheduleOtherTeamUnavailable;
        var canRequest = viewerTeam is not null && active is null && cannotCode is null;
        var cannotMessage = cannotCode is null || active is not null || viewerTeam is null
            ? null
            : cannotCode == ErrorCode.RescheduleOtherTeamUnavailable
                ? ErrorCatalog.Format(cannotCode, Name(match.OpponentOf(viewerTeam.Value), teamMap))
                : ErrorCatalog.Format(cannotCode);

        var canSend = federation.Configured && outbox.Available;
        var myFederations = viewerTeam is { } own && teamMap.GetValueOrDefault(own) is { } ownTeam
            ? await federations.ForTeamAsync(ownTeam, cancellationToken)
            : null;
        return new MatchRescheduleViewDto(
            match.Id,
            MatchMapper.ToDto(match, teamMap),
            federation.CompetitionName,
            viewerTeam,
            viewerTeam is { } t ? Name(t, teamMap) : null,
            canRequest,
            viewerTeam is null || active is not null ? null : cannotCode,
            cannotMessage,
            federation.Configured,
            federation.Addressee,
            federation.Target,
            myFederations,
            active is null ? null : ToDto(active, match, teamMap, viewerTeam, licensed, canSend, now),
            past.Select(r => ToDto(r, match, teamMap, viewerTeam, false, false, now)).ToList(),
            StampOf(match, all.Count, all.Sum(r => r.Entries.Count), all.Select(r => (DateTimeOffset?)r.UpdatedAt).Max(), now));
    }

    public static bool IsOpenNow(MatchReschedule reschedule, Match match, DateTimeOffset now) =>
        reschedule.StatusFor(match, now) is RescheduleStatus.Negotiating or RescheduleStatus.Agreed;

    // Cambia con cualquier cosa que se vea: una solicitud nueva, cada línea de la conversación, cada cambio de estado, y lo
    // que el calendario de la liga cambie del partido (su hora, su estado, que empiece).
    public static string StampOf(Match match, int count, int entries, DateTimeOffset? lastUpdatedAt, DateTimeOffset now)
    {
        var text = string.Join('|', match.Id, count, entries, lastUpdatedAt?.UtcTicks, match.KickoffAt.UtcTicks, match.Status, MatchReschedule.CanBeRequested(match, now));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
    }

    private static MatchRescheduleDto ToDto(
        MatchReschedule r, Match match, IReadOnlyDictionary<Guid, Team> teamMap, Guid? viewerTeam, bool canAct, bool canSend, DateTimeOffset now)
    {
        var status = r.StatusFor(match, now);
        var negotiating = canAct && status == RescheduleStatus.Negotiating;
        var agreedUnsent = canAct && status == RescheduleStatus.Agreed && r.FederationSentAt is null;
        var proposal = status == RescheduleStatus.Negotiating ? r.CurrentProposal : null;
        var awaiting = proposal is null ? (Guid?)null : r.OtherTeam(proposal.TeamId!.Value);

        return new MatchRescheduleDto(
            r.Id, r.MatchId, status,
            r.RequestedByTeamId, Name(r.RequestedByTeamId, teamMap),
            r.RespondingTeamId, Name(r.RespondingTeamId, teamMap),
            r.OriginalKickoffAt, r.AgreedKickoffAt, r.AgreedAt, r.FederationSentAt, r.FederationSentTo,
            r.CreatedAt, r.UpdatedAt, r.ClosedAt,
            proposal is null ? null : Entry(proposal, viewerTeam),
            awaiting,
            viewerTeam is not null && awaiting == viewerTeam,
            r.Entries.OrderBy(e => e.Sequence).Select(e => Entry(e, viewerTeam)).ToList(),
            CanPropose: negotiating && MatchReschedule.CanBeRequested(match, now),
            CanAccept: negotiating && awaiting == viewerTeam && proposal?.KickoffAt > now,
            CanEnd: negotiating,
            CanCancel: canAct && status == RescheduleStatus.Agreed,
            CanMessage: canAct && status is RescheduleStatus.Negotiating or RescheduleStatus.Agreed,
            CanSend: agreedUnsent && canSend,
            CanMarkPresented: agreedUnsent);
    }

    private static RescheduleEntryDto Entry(RescheduleEntry e, Guid? viewerTeam) =>
        new(e.Id, e.Kind, e.TeamId, e.AuthorName, e.ClubId is not null, e.AuthorStaffRole, e.KickoffAt, e.Text, e.CreatedAt,
            viewerTeam is not null && e.TeamId == viewerTeam);

    public static string Name(Guid teamId, IReadOnlyDictionary<Guid, Team> teamMap) => teamMap.GetValueOrDefault(teamId)?.Name ?? "Equipo";
}
