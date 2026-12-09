using Atilen.Domain.Common;

namespace Atilen.Application.Tests.Support;

// Guardar no hace nada: los almacenes de la prueba ya están en memoria.
internal sealed class NoSaves : IUnitOfWork
{
    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);
}
