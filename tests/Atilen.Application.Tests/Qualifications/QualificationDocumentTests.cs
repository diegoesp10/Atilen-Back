using Atilen.Application.Coaches.Qualifications;
using Atilen.Application.Common;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;

namespace Atilen.Application.Tests.Qualifications;

// El documento de una titulación: lo sube su dueño (PDF o imagen de verdad), sustituye al anterior y lo abren él y, si la
// titulación es pública y lo enseña, cualquier otra cuenta con sesión. Lo privado responde como si no existiera.
public class QualificationDocumentTests
{
    [Fact]
    public async Task A_new_document_replaces_the_previous_one_and_its_file()
    {
        var f = new QualificationFixture();
        var qualification = await f.AddAsync(f.AbelUser, QualificationFixture.Request());
        await f.Upload(f.AbelUser).Handle(QualificationFixture.Document(qualification.Id, QualificationFixture.Pdf, "application/pdf"), default);

        var list = await f.Upload(f.AbelUser).Handle(
            QualificationFixture.Document(qualification.Id, QualificationFixture.Jpeg, "image/jpeg", @"C:\fakepath\Título ""UEFA"".jpg"), default);

        var document = Assert.Single(list).Document;
        Assert.NotNull(document);
        Assert.Equal(("Título UEFA.jpg", "image/jpeg", (long)QualificationFixture.Jpeg.Length), (document.FileName, document.ContentType, document.SizeBytes));
        Assert.Equal($"/api/coaches/{f.Abel.Id}/qualifications/{qualification.Id}/document", document.Url);
        Assert.Equal([QualificationFixture.Jpeg], f.Files.Values);
    }

    [Fact]
    public async Task A_file_that_is_not_what_it_says_is_rejected_and_nothing_is_kept()
    {
        var f = new QualificationFixture();
        var qualification = await f.AddAsync(f.AbelUser, QualificationFixture.Request());

        var fake = await Assert.ThrowsAsync<DomainException>(() =>
            f.Upload(f.AbelUser).Handle(QualificationFixture.Document(qualification.Id, "hola"u8.ToArray(), "application/pdf"), default));

        Assert.Equal(ErrorCode.QualificationDocumentFormat, fake.Code);
        Assert.Empty(f.Files);
        Assert.Null(Assert.Single(f.Store.All).Document);
    }

    [Fact]
    public async Task Others_open_the_document_only_when_the_qualification_is_public_and_shows_it()
    {
        var f = new QualificationFixture();
        var qualification = await f.AddAsync(f.AbelUser, QualificationFixture.Request());
        await f.Upload(f.AbelUser).Handle(QualificationFixture.Document(qualification.Id, QualificationFixture.Pdf, "application/pdf"), default);
        var open = new OpenQualificationDocumentQuery(f.Abel.Id, qualification.Id);

        Assert.Equal(QualificationFixture.Pdf, await QualificationFixture.ReadAsync(await f.Open(f.AbelUser).Handle(open, default)));
        await Assert.ThrowsAsync<NotFoundException>(() => f.Open(f.FisioUser).Handle(open, default));

        await f.Update(f.AbelUser).Handle(new UpdateQualificationCommand(qualification.Id, QualificationFixture.Request(isPublic: true)), default);
        var hidden = await Assert.ThrowsAsync<NotFoundException>(() => f.Open(f.PelayoUser).Handle(open, default));
        Assert.Equal(ErrorCode.QualificationDocumentNotFound, hidden.Code);

        await f.Update(f.AbelUser).Handle(new UpdateQualificationCommand(qualification.Id, QualificationFixture.Request(isPublic: true, showsDocument: true)), default);
        foreach (var viewer in new[] { f.FisioUser, f.PelayoUser })
            Assert.Equal(QualificationFixture.Pdf, await QualificationFixture.ReadAsync(await f.Open(viewer).Handle(open, default)));

        // Con el id de otro técnico en la ruta no se abre aunque el documento sea público.
        await Assert.ThrowsAsync<NotFoundException>(() => f.Open(f.FisioUser).Handle(open with { CoachId = f.Fisio.Id }, default));
    }

    [Fact]
    public async Task Removing_the_document_keeps_the_qualification()
    {
        var f = new QualificationFixture();
        var qualification = await f.AddAsync(f.AbelUser, QualificationFixture.Request(isPublic: true, showsDocument: true));
        await f.Upload(f.AbelUser).Handle(QualificationFixture.Document(qualification.Id, QualificationFixture.Pdf, "application/pdf"), default);

        var left = Assert.Single(await f.RemoveDocument(f.AbelUser).Handle(new DeleteQualificationDocumentCommand(qualification.Id), default));

        Assert.Null(left.Document);
        Assert.Empty(f.Files);
        await Assert.ThrowsAsync<NotFoundException>(() => f.Open(f.AbelUser).Handle(new OpenQualificationDocumentQuery(f.Abel.Id, qualification.Id), default));
    }
}
