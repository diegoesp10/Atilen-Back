using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Clubs;
using Atilen.Domain.Licensing;
using Atilen.Domain.Players;
using Atilen.Domain.Squads;

namespace Atilen.Application.Licensing;

public sealed record GetLicensingStatusQuery : IQuery<LicensingStatusDto>;

internal sealed class GetLicensingStatusHandler(
    ICurrentUser currentUser,
    ILicenseGate gate,
    ILicenseStore licenses,
    IClubStore clubs,
    ISquadStore squads,
    IPlayerStore players,
    LicenseDescriber describer,
    TimeProvider clock) : IQueryHandler<GetLicensingStatusQuery, LicensingStatusDto>
{
    public async Task<LicensingStatusDto> Handle(GetLicensingStatusQuery query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is not { } userId) throw new UnauthenticatedException();
        var today = SquadAccess.Today(clock);
        var list = new List<ClubLicenseDto>();

        if (currentUser.ClubId is { } clubId && await clubs.GetByIdAsync(clubId, cancellationToken) is { } club)
        {
            list.Add(await describer.DescribeAsync(await gate.EnsureForClubAsync(club, cancellationToken), cancellationToken));
        }
        else
        {
            var ownTeams = new List<Guid>();
            if (currentUser.CoachId is { } coachId)
                ownTeams.AddRange((await squads.GetRefsByCoachAsync(coachId, today, cancellationToken)).Select(s => s.TeamId));
            else if (await players.GetByUserIdAsync(userId, cancellationToken) is { } player
                && await squads.GetByPlayerAsync(player.Id, cancellationToken) is { } own)
                ownTeams.Add(own.TeamId);

            // Una licencia por club, con solo los equipos de la cuenta.
            var byClub = new Dictionary<Guid, (Club Club, HashSet<Guid> Teams)>();
            foreach (var teamId in ownTeams.Distinct())
            {
                if (await clubs.GetByTeamAsync(teamId, cancellationToken) is not { } owner) continue;
                if (!byClub.TryGetValue(owner.Id, out var entry)) byClub[owner.Id] = entry = (owner, []);
                entry.Teams.Add(teamId);
            }
            foreach (var (owner, teams) in byClub.Values)
                list.Add(await describer.DescribeAsync(await gate.EnsureForClubAsync(owner, cancellationToken), cancellationToken, teams));
        }

        var licensed = await gate.IsViewerLicensedAsync(currentUser, cancellationToken);
        var accountLicensed = await gate.HasAccountLicenseAsync(currentUser, cancellationToken);
        return new LicensingStatusDto(licensed, list, await describer.CatalogAsync(cancellationToken), accountLicensed,
            await IndividualAsync(licensed, cancellationToken));
    }

    // La individual se enseña si ya existe o si hace falta (no le cubre ningún club: HasAccountLicenseAsync ya ha
    // estrenado su prueba); a quien le cubre su club y nunca la ha tenido no se le crea.
    private async Task<IndividualLicenseDto?> IndividualAsync(bool coveredByClub, CancellationToken cancellationToken)
    {
        var license = currentUser.CoachId is { } coachId ? await licenses.GetByCoachAsync(coachId, cancellationToken)
            : currentUser.PlayerId is { } playerId ? await licenses.GetByPlayerAsync(playerId, cancellationToken)
            : null;
        return license is null ? null : await describer.DescribeIndividualAsync(license, coveredByClub, cancellationToken);
    }
}
