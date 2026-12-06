using System.ComponentModel;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Licensing;
using Atilen.Application.Videos;
using Atilen.Domain.Alerts;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Highlights;
using Atilen.Domain.Licensing;
using Atilen.Domain.Squads;

namespace Atilen.Application.Highlights;

public sealed record HighlightQuotaDto(
    [property: Description("Jugadas que tiene en su biblioteca.")]
    int Saved,
    [property: Description("Las que puede tener como mucho (LicensingSettings.HighlightsPerAccount): el cuerpo técnico, o el jugador con su licencia.")]
    int Max,
    [property: Description("Club que le cubre las jugadas: el de su plantilla. null sin club o sin licencia de club vigente.")]
    string? ClubName,
    [property: Description("Jugadas que el club le cubre a la vez (HighlightsPerPlayer). null al cuerpo técnico, al que el club se las cubre todas hasta Max, y sin club.")]
    int? ClubIncluded,
    [property: Description("Cuántas de las suyas cubre ahora el club.")]
    int ClubUsed,
    [property: Description("Tiene su licencia individual en vigor (prueba o pagada): pasa de las que cubre el club, hasta Max.")]
    bool OwnLicense,
    [property: Description("Puede guardar una más ahora.")]
    bool CanSave);

// Cuántas jugadas puede tener una cuenta y quién cubre la siguiente (decidido por Diego el 06-12-2026). Al cuerpo técnico se
// las cubre todas el club de la plantilla, hasta HighlightsPerAccount. A cada jugador, su club le cubre HighlightsPerPlayer a
// la vez; con su licencia individual en vigor puede tener más, hasta HighlightsPerAccount, y esas las cubre ella (no cuentan
// en el club).
internal sealed record HighlightAllowance(bool Staff, int Saved, int Max, Club? Club, int? ClubIncluded, int ClubUsed, bool OwnLicense)
{
    private bool Full => Saved >= Max;

    private bool ClubHasRoom => Club is not null && (ClubIncluded is not { } included || ClubUsed < included);

    public bool CanSave => !Full && (Staff || ClubHasRoom || OwnLicense);

    // El club que cubre la siguiente mientras le queden plazas; si no, la cubre su licencia (null).
    public Guid? NextCover => ClubHasRoom ? Club!.Id : null;

    public void EnsureCanSave()
    {
        if (Full) throw new ConflictException(ErrorCode.HighlightLimitReached, Max);
        if (!CanSave) throw new ConflictException(ErrorCode.HighlightClubQuotaFull, ClubIncluded ?? 0, Max);
    }

    public HighlightQuotaDto ToDto() => new(Saved, Max, Club?.Name, ClubIncluded, ClubUsed, OwnLicense, CanSave);
}

internal sealed class HighlightAllowances(IHighlightStore highlights, ILicenseStore licenses, ILicensingCatalog catalog, TimeProvider clock)
{
    public async Task<HighlightAllowance> ForAsync(HighlightOwner owner, Club? club, CancellationToken cancellationToken) =>
        (await ForAsync([owner], club, cancellationToken))[owner.UserId];

    // club: el que cubriría sus jugadas (el del equipo del vídeo, o el de su plantilla); null si no le cubre ninguno.
    public async Task<IReadOnlyDictionary<Guid, HighlightAllowance>> ForAsync(
        IReadOnlyCollection<HighlightOwner> owners, Club? club, CancellationToken cancellationToken)
    {
        var distinct = owners.DistinctBy(o => o.UserId).ToList();
        if (distinct.Count == 0) return new Dictionary<Guid, HighlightAllowance>();

        var settings = await catalog.GetAsync(cancellationToken);
        var counts = await highlights.CountAsync(distinct.Select(o => o.UserId).ToList(), club?.Id, cancellationToken);
        var playerIds = distinct.Select(o => o.PlayerId).OfType<Guid>().ToList();
        var today = SquadAccess.Today(clock);
        var licensed = playerIds.Count == 0
            ? []
            : (await licenses.GetByPlayersAsync(playerIds, cancellationToken)).Where(l => l.IsActiveOn(today)).Select(l => l.PlayerId).OfType<Guid>().ToHashSet();

        return distinct.ToDictionary(o => o.UserId, o =>
        {
            var count = counts.GetValueOrDefault(o.UserId);
            return o.PlayerId is { } playerId
                ? new HighlightAllowance(false, count.Total, settings.HighlightsPerAccount, club, club is null ? null : settings.HighlightsPerPlayer,
                    count.CoveredByClub, licensed.Contains(playerId))
                : new HighlightAllowance(true, count.Total, settings.HighlightsPerAccount, club, null, count.CoveredByClub, false);
        });
    }
}

// Cuando un jugador deja la plantilla (le dan de baja o se va él) y no sigue en otro equipo del club, las jugadas que le
// cubría el club pasan a su cuenta: las sigue teniendo y viendo, y el club deja de contarlas en sus plazas y en su espacio.
// Se le avisa. Lo guarda quien llama, con la baja.
internal sealed class HighlightCoverRelease(
    IHighlightStore highlights, IClubStore clubs, ISquadStore squads, IAlertStore alerts, ILicensingCatalog catalog)
{
    public async Task ReleaseAsync(Squad left, Guid playerId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var club = await clubs.GetByTeamAsync(left.TeamId, cancellationToken);
        if (club is null) return;

        var covered = await highlights.GetCoveredByClubAsync(playerId, club.Id, cancellationToken);
        if (covered.Count == 0) return;

        // Pasa a otro equipo del club (del filial al primer equipo, por ejemplo): se las sigue cubriendo.
        var teamIds = ClubVideoSpace.TeamIds(club);
        var stays = (await squads.GetAllByPlayerAsync(playerId, cancellationToken))
            .Any(s => s.Id != left.Id && teamIds.Contains(s.TeamId) && s.IsMember(playerId));
        if (stays) return;

        foreach (var highlight in covered)
            highlight.ReleaseClubCover(club.Id, now);

        var max = (await catalog.GetAsync(cancellationToken)).HighlightsPerAccount;
        var kept = covered.Count == 1 ? "tu jugada sigue" : $"tus {covered.Count} jugadas siguen";
        alerts.Add(Alert.ForPlayer(playerId, AlertKind.HighlightCoverEnded, $"highlight-cover:{club.Id:N}:{now.UtcTicks}",
            "Tus jugadas pasan a tu cuenta",
            $"Ya no estás en la plantilla del {club.Name}: {kept} en «Mis jugadas», pero el club ya no te las cubre. Con tu licencia puedes guardar hasta {max}.",
            "/mis-jugadas", null, now));
    }
}

// Las jugadas de la cuenta y quién se las cubre, para «Mis jugadas» y la Agenda del técnico. Al jugador, las de su plantilla
// de ahora; al técnico, todas (se las cubre el club de cada vídeo).
public sealed record GetMyHighlightQuotaQuery : IQuery<HighlightQuotaDto>;

internal sealed class GetMyHighlightQuotaHandler(
    ICurrentUser currentUser,
    ISquadStore squads,
    IClubStore clubs,
    ILicenseGate gate,
    HighlightAllowances allowances) : IQueryHandler<GetMyHighlightQuotaQuery, HighlightQuotaDto>
{
    public async Task<HighlightQuotaDto> Handle(GetMyHighlightQuotaQuery query, CancellationToken cancellationToken)
    {
        var owner = HighlightOwners.Current(currentUser);
        Club? club = null;
        if (owner.PlayerId is { } playerId && await squads.GetByPlayerAsync(playerId, cancellationToken) is { } squad
            && await gate.StatusForTeamAsync(squad.TeamId, cancellationToken) != LicenseStatus.Expired)
            club = await clubs.GetByTeamAsync(squad.TeamId, cancellationToken);

        return (await allowances.ForAsync(owner, club, cancellationToken)).ToDto();
    }
}
