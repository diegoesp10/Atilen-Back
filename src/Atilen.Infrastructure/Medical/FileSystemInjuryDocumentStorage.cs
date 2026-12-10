using Atilen.Application.Abstractions.Medical;
using Atilen.Infrastructure.Storage;
using Microsoft.Extensions.Options;

namespace Atilen.Infrastructure.Medical;

// Los informes médicos, en su propia carpeta (datos de salud): aparte de los demás documentos.
internal sealed class FileSystemInjuryDocumentStorage(IOptions<InjuryDocumentOptions> options) : IInjuryDocumentStorage
{
    private readonly FileSystemDocumentStore _store = new(options.Value.Directory);

    public Task<string> SaveAsync(Guid injuryId, byte[] content, string contentType, CancellationToken cancellationToken) =>
        _store.SaveAsync(injuryId, content, contentType, cancellationToken);

    public Task<Stream?> OpenReadAsync(string key, CancellationToken cancellationToken) => _store.OpenReadAsync(key);

    public Task DeleteAsync(string key, CancellationToken cancellationToken) => _store.DeleteAsync(key);
}
