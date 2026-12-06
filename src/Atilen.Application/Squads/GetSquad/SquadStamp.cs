using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Atilen.Domain.Squads;

namespace Atilen.Application.Squads.GetSquad;

// Huella de la página de la plantilla: fichas (nombre, posición, cuenta, código personal, baja), cuerpo técnico, ajustes,
// lesiones con sus informes, posibles lesiones de las crónicas y las actas de la temporada. La página la pregunta cada
// pocos segundos y solo vuelve a pedir lo suyo (plantilla, tabla de la temporada, lesiones, sanciones) cuando cambia: así
// sale lo que cambia otro miembro del cuerpo técnico desde su cuenta, o el club, sin recargar. Lleva el día, porque el
// cuerpo técnico vigente y los días de baja dependen de él. El detalle de la plantilla trae la misma.
internal static class SquadStamp
{
    public static string Of(SquadStampRow row, DateOnly today)
    {
        var text = new StringBuilder(today.ToString("yyyyMMdd", CultureInfo.InvariantCulture))
            .Append('|').Append((int)row.Visibility).Append('|').Append(row.CallUpSize);
        foreach (var p in row.Players.OrderBy(p => p.Id))
            text.Append("|p").Append(p.Id).Append(';').Append(p.FullName).Append(';').Append((int?)p.Position).Append(';')
                .Append(p.PlayerId).Append(';').Append(p.InviteCode).Append(';').Append((int)p.Status).Append(';').Append(p.LeftAt?.UtcTicks);
        foreach (var s in row.Staff.OrderBy(s => s.CoachId).ThenBy(s => s.LeftAt))
            text.Append("|s").Append(s.CoachId).Append(';').Append((int)s.Role).Append(';').Append(s.LeftAt?.UtcTicks).Append(';').Append(s.ValidUntil?.DayNumber);
        Append(text, 'i', row.Injuries);
        Append(text, 'd', row.InjuryDocuments);
        Append(text, 'c', row.InjuryProposals);
        text.Append("|a").Append(row.Sheets.Count).Append(';').Append(row.Sheets.Last?.UtcTicks);
        text.Append("|o").Append(row.OfficialSheets.Count).Append(';').Append(row.OfficialSheets.Last?.UtcTicks);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())))[..16];
    }

    private static void Append(StringBuilder text, char kind, IEnumerable<SquadStampItem> items)
    {
        foreach (var item in items.OrderBy(i => i.Id))
            text.Append('|').Append(kind).Append(item.Id).Append(';').Append(item.At.UtcTicks);
    }
}
