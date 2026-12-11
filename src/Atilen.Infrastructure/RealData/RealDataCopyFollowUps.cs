using Atilen.Application.Jobs;
using Atilen.Infrastructure.Jobs;

namespace Atilen.Infrastructure.RealData;

// Lo que se lanza en cuanto una copia de los datos reales trae cambios, sin esperar a su hora. Lo decide el trabajo
// «Datos reales» (RealDataCopyWorker), que es quien tiene el planificador; el copiador solo dice qué tablas han cambiado.
internal static class RealDataCopyFollowUps
{
    public static void Launch(JobScheduler scheduler, RealDataCopy copy)
    {
        // Sanciones nuevas o cambiadas del comité: los avisos salen ya.
        if (copy.Changed("CommitteeResolutions", "CommitteeSanctions"))
            scheduler.Launch(JobNames.SuspensionAlerts);

        // Actas oficiales nuevas o cerradas: el aviso a los dos equipos de cada partido sale ya.
        if (copy.Changed("OfficialSheets"))
            scheduler.Launch(JobNames.OfficialSheetAlerts);

        // Lo mismo con las lesiones que cuentan las crónicas: las propuestas salen ya.
        if (copy.Changed("MatchInjuryMentions"))
            scheduler.Launch(JobNames.InjuryProposals);

        if (copy.Changed("Matches"))
        {
            // Un partido con fecha nueva puede ser un cambio de horario que la federación acaba de aplicar.
            scheduler.Launch(JobNames.MatchReschedules);
            // Resultados nuevos o corregidos (la jornada de las ligas, el resultado de un acta cerrada): los aciertos de la
            // previa se ponen al día ya, liga a liga y jornada a jornada; si se están calculando, se repiten al acabar.
            scheduler.Chain(JobNames.PreviewAccuracy);
        }
    }
}
