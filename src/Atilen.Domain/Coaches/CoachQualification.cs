using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;

namespace Atilen.Domain.Coaches;

// Una titulación de un miembro del cuerpo técnico (entrenador, ayudante, fisio, preparador...), como en un currículum: su
// título de entrenador, sus estudios, un máster o un curso, dónde lo hizo y cuándo, con el documento que lo acredita si
// quiere subirlo. La escribe el propio técnico y solo él la cambia; Atilen no comprueba que sea verdad.
public sealed class CoachQualification : AggregateRoot
{
    public const int MaxPerCoach = 30;
    public const int TitleMaxLength = 120;
    public const int InstitutionMaxLength = 120;
    public const int DetailsMaxLength = 500;
    public const int FirstYear = 1950;

    public Guid CoachId { get; private set; }
    public QualificationKind Kind { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string? Institution { get; private set; }
    public int? StartYear { get; private set; }
    public int? EndYear { get; private set; }
    public bool InProgress { get; private set; }
    public string? Details { get; private set; }
    public bool IsPublic { get; private set; }
    public bool ShowsDocument { get; private set; }
    public QualificationDocument? Document { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    private CoachQualification() { }

    public static CoachQualification Create(Guid coachId, QualificationEntry entry, QualificationVisibility visibility, DateTimeOffset now)
    {
        var qualification = new CoachQualification
        {
            Id = NewId(),
            CoachId = Guard.NotEmpty(coachId, nameof(coachId)),
            CreatedAt = now,
        };
        qualification.Update(entry, visibility, now);
        return qualification;
    }

    public void Update(QualificationEntry entry, QualificationVisibility visibility, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(visibility);

        if (!Enum.IsDefined(entry.Kind))
            throw new DomainException(ErrorCode.QualificationInvalidKind);

        // Mientras la cursa no tiene año de fin; ya terminada, ninguno de los dos puede ser de un año que no ha llegado.
        var endYear = entry.InProgress ? null : entry.EndYear;
        var thisYear = SpainTime.Today(now).Year;
        if (OutOfRange(entry.StartYear, thisYear) || OutOfRange(endYear, thisYear) || entry.StartYear > endYear)
            throw new DomainException(ErrorCode.QualificationYears, FirstYear);

        Kind = entry.Kind;
        Title = Guard.NotEmpty(entry.Title, "título", TitleMaxLength);
        Institution = Optional(entry.Institution, "centro", InstitutionMaxLength);
        StartYear = entry.StartYear;
        EndYear = endYear;
        InProgress = entry.InProgress;
        Details = Optional(entry.Details, "detalles", DetailsMaxLength);
        IsPublic = visibility.IsPublic;
        ShowsDocument = visibility.ShowsDocument;
        UpdatedAt = now;
    }

    public bool IsVisibleTo(Guid? coachId) => IsPublic || coachId == CoachId;

    public bool DocumentVisibleTo(Guid? coachId) => Document is not null && (coachId == CoachId || (IsPublic && ShowsDocument));

    // Devuelve el que había, para que quien lo sustituye borre su fichero.
    public QualificationDocument? AttachDocument(QualificationDocument document, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(document);
        var previous = Document;
        Document = document;
        UpdatedAt = now;
        return previous;
    }

    public QualificationDocument? RemoveDocument(DateTimeOffset now)
    {
        var previous = Document;
        Document = null;
        UpdatedAt = now;
        return previous;
    }

    private static bool OutOfRange(int? year, int thisYear) => year is { } y && (y < FirstYear || y > thisYear);

    private static string? Optional(string? value, string name, int maxLength) =>
        string.IsNullOrWhiteSpace(value) ? null : Guard.NotEmpty(value, name, maxLength);
}
