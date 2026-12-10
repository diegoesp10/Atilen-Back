using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Audit;
using Atilen.Application.Common;
using Atilen.Domain.Audit;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;

namespace Atilen.Application.Privacy.Export;

// «Descargar mis datos» (derechos de acceso y portabilidad, arts. 15 y 20 del RGPD): un ZIP con todo lo que Atilen guarda
// de la cuenta que lo pide. Es un comando porque queda anotado en el registro de actividad.
public sealed record ExportMyDataCommand : ICommand<PersonalDataArchiveFile>;

// Una descarga cada 5 minutos y 5 al día por cuenta: el ZIP lleva los documentos y puede pesar.
internal sealed class DataExportLimiter(TimeProvider clock)
    : PerAccountLimiter(clock, TimeSpan.FromMinutes(5), TimeSpan.FromDays(1), maxPerWindow: 5);

internal sealed class ExportMyDataHandler(
    ICurrentUser currentUser,
    IPersonalDataReports reports,
    PersonalDataArchive archive,
    DataExportLimiter limiter,
    IAuditLog audit,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<ExportMyDataCommand, PersonalDataArchiveFile>
{
    public async Task<PersonalDataArchiveFile> Handle(ExportMyDataCommand command, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is not { } userId)
            throw new UnauthenticatedException();

        // El administrador no tiene datos propios en una cuenta: solo los clubes, los técnicos y los jugadores.
        if (currentUser.AccountType is not { } type)
            throw new ForbiddenException(ErrorCode.AuthForbidden);

        if (!limiter.TryAcquire(userId, out var retryAfter))
            throw new ConflictException(ErrorCode.PrivacyExportTooSoon, Math.Max(1, (int)Math.Ceiling(retryAfter.TotalMinutes)));

        var now = clock.GetUtcNow();
        var subject = new PersonalDataSubject(userId, type, currentUser.PlayerId, currentUser.CoachId, currentUser.ClubId);
        var snapshot = await reports.ReadAsync(subject, now, cancellationToken) ?? throw new UnauthenticatedException();

        var content = await archive.WriteAsync(snapshot, cancellationToken);
        try
        {
            var files = snapshot.Files.Count;
            await audit.RecordAsync(AuditAction.DataExported, files == 0
                ? "Descarga de sus datos"
                : $"Descarga de sus datos, con {files} {(files == 1 ? "fichero" : "ficheros")}", cancellationToken: cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            await content.DisposeAsync();
            throw;
        }

        return new PersonalDataArchiveFile(content, $"atilen-mis-datos-{SpainTime.Local(now):yyyy-MM-dd}.zip");
    }
}
