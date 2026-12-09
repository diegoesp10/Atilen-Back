using Atilen.Infrastructure.Jobs;
using Microsoft.EntityFrameworkCore;

namespace Atilen.Infrastructure.RealData;

// Lo que deja una copia: el resumen para su historial y las tablas que han cambiado, de las que depende lo que se lanza
// después (RealDataCopyFollowUps).
internal sealed record RealDataCopy(JobOutcome Outcome, IReadOnlyList<RealDataTableChanges> Changes)
{
    public static RealDataCopy Unchanged(JobOutcome outcome) => new(outcome, []);

    public bool Changed(params string[] tables) => Changes.Any(c => tables.Contains(c.Table));
}
