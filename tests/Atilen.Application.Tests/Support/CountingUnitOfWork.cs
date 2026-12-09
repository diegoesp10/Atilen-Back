using Atilen.Domain.Common;

namespace Atilen.Application.Tests.Support;

// Cuenta las veces que se guarda, para comprobar cuándo se guarda y cuándo no.
internal sealed class CountingUnitOfWork : IUnitOfWork
{
    public int Saves { get; private set; }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        Saves++;
        return Task.FromResult(1);
    }
}
