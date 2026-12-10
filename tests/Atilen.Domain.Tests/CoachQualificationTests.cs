using Atilen.Domain.Coaches;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;

namespace Atilen.Domain.Tests;

// Una titulación del cuerpo técnico: lo escrito se limpia, los años tienen sentido y de entrada solo la ve su dueño.
public class CoachQualificationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Owner = Guid.NewGuid();

    private static QualificationEntry Entry(int? start = 2021, int? end = 2022, bool inProgress = false, string title = "  Licencia UEFA B  ") =>
        new(QualificationKind.CoachingLicense, title, "   ", start, end, inProgress, "");

    [Fact]
    public void Text_is_trimmed_and_blank_optional_fields_are_left_empty()
    {
        var qualification = CoachQualification.Create(Owner, Entry(), QualificationVisibility.Private, Now);

        Assert.Equal(("Licencia UEFA B", (string?)null, (string?)null), (qualification.Title, qualification.Institution, qualification.Details));
    }

    [Fact]
    public void While_studying_it_has_no_end_year()
    {
        var qualification = CoachQualification.Create(Owner, Entry(2025, 2029, inProgress: true), QualificationVisibility.Private, Now);

        Assert.Equal((2025, (int?)null, true), (qualification.StartYear, qualification.EndYear, qualification.InProgress));
    }

    [Theory]
    [InlineData(2023, 2021)]
    [InlineData(2021, 2027)]
    [InlineData(2027, null)]
    [InlineData(1949, 1952)]
    public void Years_out_of_order_or_out_of_range_are_rejected(int? start, int? end)
    {
        var error = Assert.Throws<DomainException>(() => CoachQualification.Create(Owner, Entry(start, end), QualificationVisibility.Private, Now));

        Assert.Equal(ErrorCode.QualificationYears, error.Code);
    }

    [Fact]
    public void A_title_is_required()
    {
        var error = Assert.Throws<DomainException>(() => CoachQualification.Create(Owner, Entry(title: " "), QualificationVisibility.Private, Now));

        Assert.Equal(ErrorCode.CommonRequired, error.Code);
    }

    [Fact]
    public void Others_see_it_only_when_public_and_the_document_only_when_he_also_shows_it()
    {
        var other = Guid.NewGuid();
        var qualification = CoachQualification.Create(Owner, Entry(), new QualificationVisibility(false, true), Now);
        qualification.AttachDocument(QualificationDocument.Create("titulo.pdf", "application/pdf", 100, "clave.pdf", Now), Now);

        Assert.Equal((true, true, false, false), (qualification.IsVisibleTo(Owner), qualification.DocumentVisibleTo(Owner), qualification.IsVisibleTo(other), qualification.DocumentVisibleTo(null)));

        qualification.Update(Entry(), new QualificationVisibility(true, false), Now);
        Assert.Equal((true, false), (qualification.IsVisibleTo(other), qualification.DocumentVisibleTo(other)));

        qualification.Update(Entry(), new QualificationVisibility(true, true), Now);
        Assert.True(qualification.DocumentVisibleTo(other));
    }

    [Fact]
    public void Attaching_a_document_hands_back_the_one_it_replaces()
    {
        var qualification = CoachQualification.Create(Owner, Entry(), QualificationVisibility.Private, Now);
        var first = QualificationDocument.Create("uno.pdf", "application/pdf", 100, "uno.pdf", Now);

        Assert.Null(qualification.AttachDocument(first, Now));
        Assert.Same(first, qualification.AttachDocument(QualificationDocument.Create("dos.png", "image/png", 100, "dos.png", Now), Now));
        Assert.Equal("dos.png", qualification.RemoveDocument(Now)!.FileName);
        Assert.Null(qualification.Document);
    }

    [Fact]
    public void A_document_must_be_a_pdf_or_an_image_up_to_ten_megabytes()
    {
        Assert.Equal(ErrorCode.QualificationDocumentFormat,
            Assert.Throws<DomainException>(() => QualificationDocument.Create("x.docx", "application/msword", 100, "k", Now)).Code);
        Assert.Equal(ErrorCode.QualificationDocumentTooLarge,
            Assert.Throws<DomainException>(() => QualificationDocument.Create("x.pdf", "application/pdf", QualificationDocument.MaxBytes + 1, "k", Now)).Code);
    }
}
