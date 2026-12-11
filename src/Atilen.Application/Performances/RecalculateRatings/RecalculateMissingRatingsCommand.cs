using Atilen.Application.Abstractions.Messaging;
using Atilen.Domain.Common;
using Atilen.Domain.Matches;
using Atilen.Domain.Performances;
using Atilen.Domain.Squads;
using Microsoft.Extensions.Logging;

namespace Atilen.Application.Performances.RecalculateRatings;

public sealed record RecalculateMissingRatingsCommand : ICommand<int>;

internal sealed class RecalculateMissingRatingsHandler(
    IPerformanceStore performances,
    ISquadStore squads,
    IMatchStore matches,
    OfficialSheetRatings officialRatings,
    IUnitOfWork unitOfWork,
    ILogger<RecalculateMissingRatingsHandler> logger) : ICommandHandler<RecalculateMissingRatingsCommand, int>
{
    public async Task<int> Handle(RecalculateMissingRatingsCommand command, CancellationToken cancellationToken)
    {
        // Siguen sin nota las de partidos que aún esperan su resultado: solo cuentan las que la toman.
        var pending = await performances.GetWithoutRatingAsync(cancellationToken);
        await RatingRecalculator.RecalculateAsync(pending, [], matches, cancellationToken, squads);
        var recalculated = pending.Count(l => l.Rating is not null);
        // Los goles encajados con cada uno en el campo, por si el acta oficial llegó o cambió con la API parada.
        var fromSheets = await officialRatings.SyncAllAsync(cancellationToken);
        if (recalculated + fromSheets == 0) return 0;
        await unitOfWork.SaveChangesAsync(cancellationToken);

        if (recalculated > 0) logger.LogInformation("Notas calculadas con los datos para {Count} líneas de acta que no la tenían", recalculated);
        if (fromSheets > 0) logger.LogInformation("Notas recalculadas con los goles encajados en el campo (acta oficial) para {Count} líneas de acta", fromSheets);
        return recalculated + fromSheets;
    }
}
