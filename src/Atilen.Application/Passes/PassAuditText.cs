using Atilen.Domain.Matches;
using Atilen.Domain.Passes;
using Atilen.Domain.Teams;

namespace Atilen.Application.Passes;

// Cómo sale un pase en el registro de actividad: el partido, lo que abre, el precio y para quién.
internal static class PassAuditText
{
    public static async Task<string> DescribeAsync(MatchPass pass, Match? match, ITeamStore teams, CancellationToken cancellationToken)
    {
        var teamMap = match is null ? new Dictionary<Guid, Team>() : await PassContext.TeamsOfAsync([match], teams, cancellationToken);
        var price = pass.IsFree ? "gratis" : Licensing.LicenseTexts.Money(pass.PriceCents, pass.Currency);
        var download = pass.AllowsDownload ? ", con descarga" : "";
        var recipient = pass.ForUserName ?? pass.Recipient;
        return $"{PassLedger.SaleDescription(pass, match, teamMap)}{download}, {price}{(recipient is null ? "" : $", para {recipient}")}";
    }

    public static string Detail(MatchPass pass) => $"Pase {pass.Id}, plantilla {pass.SquadId}";
}
