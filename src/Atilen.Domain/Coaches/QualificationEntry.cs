namespace Atilen.Domain.Coaches;

public enum QualificationKind
{
    CoachingLicense = 1,
    OfficialStudies = 2,
    Postgraduate = 3,
    Course = 4,
    Other = 9,
}

// Lo que escribe el técnico de una titulación, tal cual llega: CoachQualification lo valida y lo normaliza al guardarlo.
public sealed record QualificationEntry(
    QualificationKind Kind,
    string Title,
    string? Institution,
    int? StartYear,
    int? EndYear,
    bool InProgress,
    string? Details);

// Quién la ve: de entrada solo su dueño. Pública, sale en su perfil para cualquier cuenta con sesión; el documento, solo si
// además lo enseña (puede llevar datos que no quiere dar, como el DNI).
public sealed record QualificationVisibility(bool IsPublic, bool ShowsDocument)
{
    public static readonly QualificationVisibility Private = new(false, false);
}
