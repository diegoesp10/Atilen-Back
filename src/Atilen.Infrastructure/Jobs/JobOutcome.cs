namespace Atilen.Infrastructure.Jobs;

// Quiet: no había nada que hacer y la ejecución no se guarda en el historial (la copia de los datos reales sin cambios).
internal sealed record JobOutcome(string Summary, IReadOnlyList<string> Errors, bool Quiet = false);
