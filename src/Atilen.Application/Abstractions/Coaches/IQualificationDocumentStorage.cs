namespace Atilen.Application.Abstractions.Coaches;

// Ficheros que acreditan las titulaciones del cuerpo técnico. En su propia carpeta, aparte de fotos y escudos: nunca se
// sirven en abierto, solo por la API, que comprueba en cada descarga si quien lo pide puede verlo.
public interface IQualificationDocumentStorage
{
    Task<string> SaveAsync(Guid qualificationId, byte[] content, string contentType, CancellationToken cancellationToken);

    Task<Stream?> OpenReadAsync(string key, CancellationToken cancellationToken);

    Task DeleteAsync(string key, CancellationToken cancellationToken);
}

public sealed class QualificationDocumentOptions
{
    public const string SectionName = "QualificationDocuments";

    public string Directory { get; set; } = "data/qualifications";
}
