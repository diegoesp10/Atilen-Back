using Atilen.Application.Coaches.Qualifications;
using Atilen.Application.Common;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;

namespace Atilen.Application.Tests.Qualifications;

// Añadir, cambiar y borrar titulaciones: solo cuentas de técnico, cada uno las suyas, con un tope por técnico.
public class ManageQualificationTests
{
    [Fact]
    public async Task A_coach_adds_qualifications_that_come_back_like_a_cv_with_what_he_is_studying_first()
    {
        var f = new QualificationFixture();
        await f.AddAsync(f.AbelUser, QualificationFixture.Request("Licencia UEFA B", startYear: 2019, endYear: 2020));
        await f.AddAsync(f.AbelUser, QualificationFixture.Request("Licencia UEFA A", startYear: 2022, endYear: 2023));

        var list = await f.Add(f.AbelUser).Handle(new AddQualificationCommand(
            QualificationFixture.Request("Grado en CAFYD", kind: QualificationKind.OfficialStudies, startYear: 2024, endYear: 2030, inProgress: true)), default);

        Assert.Equal(["Grado en CAFYD", "Licencia UEFA A", "Licencia UEFA B"], list.Select(q => q.Title));
        var studying = list[0];
        Assert.Equal(("Estudios oficiales", true, (int?)null), (studying.KindLabel, studying.InProgress, studying.EndYear));
        Assert.All(list, q => Assert.False(q.IsPublic));
    }

    [Fact]
    public async Task Only_coach_accounts_have_qualifications()
    {
        var f = new QualificationFixture();

        var denied = await Assert.ThrowsAsync<ForbiddenException>(() =>
            f.Add(f.PelayoUser).Handle(new AddQualificationCommand(QualificationFixture.Request()), default));

        Assert.Equal(ErrorCode.AuthCoachAccountRequired, denied.Code);
        Assert.Empty(f.Store.All);
    }

    [Fact]
    public async Task A_coach_cannot_touch_another_coachs_qualification()
    {
        var f = new QualificationFixture();
        var mine = await f.AddAsync(f.AbelUser, QualificationFixture.Request(isPublic: true));

        await Assert.ThrowsAsync<NotFoundException>(() =>
            f.Update(f.FisioUser).Handle(new UpdateQualificationCommand(mine.Id, QualificationFixture.Request("Licencia UEFA Pro")), default));
        await Assert.ThrowsAsync<NotFoundException>(() => f.Delete(f.FisioUser).Handle(new DeleteQualificationCommand(mine.Id), default));

        Assert.Equal("Licencia UEFA B", Assert.Single(f.Store.All).Title);
    }

    [Fact]
    public async Task Years_cannot_be_in_the_future_nor_end_before_they_start()
    {
        var f = new QualificationFixture();

        var future = await Assert.ThrowsAsync<DomainException>(() =>
            f.Add(f.AbelUser).Handle(new AddQualificationCommand(QualificationFixture.Request(startYear: 2025, endYear: 2027)), default));
        var backwards = await Assert.ThrowsAsync<DomainException>(() =>
            f.Add(f.AbelUser).Handle(new AddQualificationCommand(QualificationFixture.Request(startYear: 2023, endYear: 2021)), default));

        Assert.Equal([ErrorCode.QualificationYears, ErrorCode.QualificationYears], [future.Code, backwards.Code]);
        Assert.Empty(f.Store.All);
    }

    [Fact]
    public async Task A_coach_has_at_most_thirty_qualifications()
    {
        var f = new QualificationFixture();
        for (var i = 0; i < CoachQualification.MaxPerCoach; i++)
            await f.Add(f.AbelUser).Handle(new AddQualificationCommand(QualificationFixture.Request($"Curso {i}", kind: QualificationKind.Course)), default);

        var full = await Assert.ThrowsAsync<ConflictException>(() =>
            f.Add(f.AbelUser).Handle(new AddQualificationCommand(QualificationFixture.Request("Uno más")), default));

        Assert.Equal(ErrorCode.QualificationLimit, full.Code);
        Assert.Equal(CoachQualification.MaxPerCoach, f.Store.All.Count);
    }

    [Fact]
    public async Task Changing_a_qualification_keeps_its_document_and_deleting_it_removes_the_file()
    {
        var f = new QualificationFixture();
        var added = await f.AddAsync(f.AbelUser, QualificationFixture.Request());
        await f.Upload(f.AbelUser).Handle(QualificationFixture.Document(added.Id, QualificationFixture.Pdf, "application/pdf"), default);

        var changed = Assert.Single(await f.Update(f.AbelUser).Handle(
            new UpdateQualificationCommand(added.Id, QualificationFixture.Request("Licencia UEFA A", isPublic: true)), default));
        Assert.Equal(("Licencia UEFA A", true), (changed.Title, changed.IsPublic));
        Assert.NotNull(changed.Document);

        Assert.Empty(await f.Delete(f.AbelUser).Handle(new DeleteQualificationCommand(added.Id), default));
        Assert.Empty(f.Files);
    }
}
