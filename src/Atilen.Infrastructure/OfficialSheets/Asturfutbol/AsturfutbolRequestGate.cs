namespace Atilen.Infrastructure.OfficialSheets.Asturfutbol;

internal sealed class AsturfutbolRequestGate
{
    public SemaphoreSlim Semaphore { get; } = new(1, 1);
}
