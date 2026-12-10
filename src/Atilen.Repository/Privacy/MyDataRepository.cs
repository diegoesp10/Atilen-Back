using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Auth;
using Atilen.Application.Privacy.Deletion;
using Atilen.Application.Privacy.Export;

namespace Atilen.Repository.Privacy;

// Los derechos de cada cuenta sobre sus datos: descargarlos y darse de baja (o cancelar la baja antes de que se cumpla).
public interface IMyDataRepository
{
    Task<PersonalDataArchiveFile> ExportAsync(CancellationToken cancellationToken = default);

    Task<AccountDeletionDto> RequestDeletionAsync(RequestAccountDeletionCommand command, CancellationToken cancellationToken = default);

    Task<AuthResponse> CancelDeletionAsync(CancelAccountDeletionCommand command, CancellationToken cancellationToken = default);
}

internal sealed class MyDataRepository(
    ICommandHandler<ExportMyDataCommand, PersonalDataArchiveFile> export,
    ICommandHandler<RequestAccountDeletionCommand, AccountDeletionDto> requestDeletion,
    ICommandHandler<CancelAccountDeletionCommand, AuthResponse> cancelDeletion) : IMyDataRepository
{
    public Task<PersonalDataArchiveFile> ExportAsync(CancellationToken cancellationToken = default) =>
        export.Handle(new ExportMyDataCommand(), cancellationToken);

    public Task<AccountDeletionDto> RequestDeletionAsync(RequestAccountDeletionCommand command, CancellationToken cancellationToken = default) =>
        requestDeletion.Handle(command, cancellationToken);

    public Task<AuthResponse> CancelDeletionAsync(CancelAccountDeletionCommand command, CancellationToken cancellationToken = default) =>
        cancelDeletion.Handle(command, cancellationToken);
}
