using Atilen.Application.Abstractions.Coaches;
using Atilen.Infrastructure.Storage;
using Microsoft.Extensions.Options;

namespace Atilen.Infrastructure.Coaches;

// Los títulos del cuerpo técnico, en su propia carpeta del volumen de datos.
internal sealed class FileSystemQualificationDocumentStorage(IOptions<QualificationDocumentOptions> options) : IQualificationDocumentStorage
{
    private readonly FileSystemDocumentStore _store = new(options.Value.Directory);

    public Task<string> SaveAsync(Guid qualificationId, byte[] content, string contentType, CancellationToken cancellationToken) =>
        _store.SaveAsync(qualificationId, content, contentType, cancellationToken);

    public Task<Stream?> OpenReadAsync(string key, CancellationToken cancellationToken) => _store.OpenReadAsync(key);

    public Task DeleteAsync(string key, CancellationToken cancellationToken) => _store.DeleteAsync(key);
}
