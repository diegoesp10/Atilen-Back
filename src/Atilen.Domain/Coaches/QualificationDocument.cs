using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;

namespace Atilen.Domain.Coaches;

// El documento que acredita una titulación (el título escaneado, una foto del diploma o el certificado en PDF). Uno por
// titulación: subir otro lo sustituye. El fichero no se sirve en abierto: solo por la API, a su dueño y, si él quiere, a
// quien vea su perfil.
public sealed class QualificationDocument
{
    public const long MaxBytes = 10L * 1024 * 1024;
    public const int FileNameMaxLength = 150;

    public string FileName { get; private set; } = string.Empty;
    public string ContentType { get; private set; } = string.Empty;
    public long SizeBytes { get; private set; }
    public string StorageKey { get; private set; } = string.Empty;
    public DateTimeOffset UploadedAt { get; private set; }

    private QualificationDocument() { }

    public static QualificationDocument Create(string? fileName, string contentType, long sizeBytes, string storageKey, DateTimeOffset now)
    {
        if (!DocumentFiles.ContentTypes.Contains(contentType))
            throw new DomainException(ErrorCode.QualificationDocumentFormat);

        if (sizeBytes is <= 0 or > MaxBytes)
            throw new DomainException(ErrorCode.QualificationDocumentTooLarge);

        return new QualificationDocument
        {
            FileName = DocumentFiles.SafeName(fileName, contentType, FileNameMaxLength),
            ContentType = contentType.ToLowerInvariant(),
            SizeBytes = sizeBytes,
            StorageKey = Guard.NotEmpty(storageKey, nameof(storageKey), 100),
            UploadedAt = now,
        };
    }
}
