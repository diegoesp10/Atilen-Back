using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Privacy.Export;

namespace Atilen.Repository.Privacy;

// Los derechos de cada cuenta sobre sus datos: descargarlos.
public interface IMyDataRepository
{
    Task<PersonalDataArchiveFile> ExportAsync(CancellationToken cancellationToken = default);
}

internal sealed class MyDataRepository(ICommandHandler<ExportMyDataCommand, PersonalDataArchiveFile> export) : IMyDataRepository
{
    public Task<PersonalDataArchiveFile> ExportAsync(CancellationToken cancellationToken = default) =>
        export.Handle(new ExportMyDataCommand(), cancellationToken);
}
