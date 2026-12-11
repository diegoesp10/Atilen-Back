using System.IO.Compression;
using System.Text.Json;
using Atilen.Application.Abstractions.Coaches;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Medical;
using Atilen.Application.Abstractions.Teams;
using Atilen.Application.Common;
using Atilen.Application.Privacy.Export;
using Atilen.Domain.Audit;
using Atilen.Domain.Common.Errors;

namespace Atilen.Application.Tests.Privacy;

public class ExportMyDataTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 18, 30, 0, TimeSpan.Zero);
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly Account Player = new(PlayerId: Guid.NewGuid(), UserId: UserId, Type: AccountType.Player);

    [Fact]
    public async Task The_archive_has_the_data_its_files_and_a_readme()
    {
        var scene = new Scene();
        scene.Stored["foto-ana.png"] = [1, 2, 3];
        scene.Stored["informe-ana"] = [4, 5];
        var photo = PersonalDataPaths.Photo("foto-ana.png");
        var report = PersonalDataPaths.InjuryDocument(2, "informe.pdf");
        scene.Snapshot = new PersonalDataSnapshot(
            Data(player: new ExportedPlayer("Ana Ojeda", "Forward", null, false, photo)),
            [new PersonalFile(photo, PersonalFileSource.Photo, "foto-ana.png"), new PersonalFile(report, PersonalFileSource.InjuryDocument, "informe-ana")]);

        var file = await scene.ExportAsync(Player);

        Assert.Equal("atilen-mis-datos-2026-12-10.zip", file.FileName);
        using var zip = await ZipOf(file);
        var data = JsonDocument.Parse(await TextOf(zip, PersonalDataPaths.Data)).RootElement;
        Assert.Equal("ana@club.test", data.GetProperty("account").GetProperty("email").GetString());
        Assert.Equal("Player", data.GetProperty("account").GetProperty("type").GetString());
        Assert.Equal("ficheros/foto.png", data.GetProperty("player").GetProperty("photo").GetString());
        var photoBytes = await BytesOf(zip, photo);
        var reportBytes = await BytesOf(zip, report);
        Assert.Equal([1, 2, 3], photoBytes);
        Assert.Equal([4, 5], reportBytes);
        var readme = await TextOf(zip, PersonalDataPaths.Readme);
        Assert.Contains("ana@club.test", readme);
        Assert.Contains("10 de diciembre de 2026, a las 19:30", readme);
        Assert.DoesNotContain("no se han podido incluir", readme);

        var entry = Assert.Single(scene.Audit.Entries);
        Assert.Equal(AuditAction.DataExported, entry.Action);
        Assert.Equal("Descarga de sus datos, con 2 ficheros", entry.Summary);
        Assert.Equal(1, scene.Saves.Saves);
    }

    [Fact]
    public async Task A_file_no_longer_stored_is_left_out_and_the_readme_says_so()
    {
        var scene = new Scene();
        var document = PersonalDataPaths.QualificationDocument(1, "titulo.pdf");
        scene.Snapshot = new PersonalDataSnapshot(Data(), [new PersonalFile(document, PersonalFileSource.QualificationDocument, "borrado")]);

        using var zip = await ZipOf(await scene.ExportAsync(Player));

        Assert.Null(zip.GetEntry(document));
        var readme = await TextOf(zip, PersonalDataPaths.Readme);
        Assert.Contains("no se han podido incluir", readme);
        Assert.Contains(document, readme);
    }

    [Fact]
    public async Task The_storage_key_never_reaches_the_data_file()
    {
        var scene = new Scene();
        scene.Stored["clave-interna-del-almacen.png"] = [9];
        var photo = PersonalDataPaths.Photo("clave-interna-del-almacen.png");
        scene.Snapshot = new PersonalDataSnapshot(
            Data(player: new ExportedPlayer("Ana Ojeda", "Forward", null, false, photo)),
            [new PersonalFile(photo, PersonalFileSource.Photo, "clave-interna-del-almacen.png")]);

        using var zip = await ZipOf(await scene.ExportAsync(Player));

        Assert.DoesNotContain("clave-interna", await TextOf(zip, PersonalDataPaths.Data));
    }

    [Fact]
    public async Task The_admin_has_no_data_of_its_own_to_download()
    {
        var scene = new Scene();

        var error = await Assert.ThrowsAsync<ForbiddenException>(() => scene.ExportAsync(new Account(UserId: Guid.NewGuid(), Admin: true)));

        Assert.Equal(ErrorCode.AuthForbidden, error.Code);
        Assert.Empty(scene.Audit.Entries);
    }

    [Fact]
    public async Task A_second_download_waits_five_minutes()
    {
        var scene = new Scene();
        (await scene.ExportAsync(Player)).Content.Dispose();

        scene.Clock.Advance(TimeSpan.FromMinutes(3));
        var error = await Assert.ThrowsAsync<ConflictException>(() => scene.ExportAsync(Player));
        Assert.Equal(ErrorCode.PrivacyExportTooSoon, error.Code);
        Assert.Equal(2, Assert.Single(error.Args));

        scene.Clock.Advance(TimeSpan.FromMinutes(2));
        (await scene.ExportAsync(Player)).Content.Dispose();
        Assert.Equal(2, scene.Audit.Entries.Count);
    }

    [Theory]
    [InlineData("../../etc/passwd", "ficheros/titulaciones/03-passwd")]
    [InlineData("titulo:nivel?1.pdf", "ficheros/titulaciones/03-titulo_nivel_1.pdf")]
    [InlineData("   ", "ficheros/titulaciones/03-documento")]
    public void Names_inside_the_archive_stay_in_their_folder(string fileName, string expected)
    {
        var path = PersonalDataPaths.QualificationDocument(3, fileName);

        Assert.Equal(expected, path);
    }

    [Fact]
    public void A_long_name_is_cut_keeping_its_extension()
    {
        var path = PersonalDataPaths.InjuryDocument(1, new string('a', 200) + ".pdf");

        Assert.EndsWith(".pdf", path);
        Assert.Equal("ficheros/lesiones/01-".Length + 80, path.Length);
    }

    private static PersonalData Data(ExportedPlayer? player = null) => new(
        Now,
        new ExportedAccount("ana@club.test", AccountType.Player, Now.AddDays(-30), Now.AddDays(-29), null),
        player, null, null, null,
        [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], []);

    private static async Task<ZipArchive> ZipOf(PersonalDataArchiveFile file)
    {
        var copy = new MemoryStream();
        await using (file.Content) await file.Content.CopyToAsync(copy);
        copy.Position = 0;
        return new ZipArchive(copy, ZipArchiveMode.Read);
    }

    private static async Task<string> TextOf(ZipArchive zip, string path)
    {
        using var reader = new StreamReader(zip.GetEntry(path)!.Open());
        return await reader.ReadToEndAsync();
    }

    private static async Task<byte[]> BytesOf(ZipArchive zip, string path)
    {
        using var copy = new MemoryStream();
        await using (var entry = zip.GetEntry(path)!.Open()) await entry.CopyToAsync(copy);
        return copy.ToArray();
    }

    private sealed class Scene : IPersonalDataReports, IPlayerPhotoStorage, IQualificationDocumentStorage, IInjuryDocumentStorage
    {
        public Scene() => Limiter = new DataExportLimiter(Clock);

        public FakeTimeProvider Clock { get; } = new(Now);

        public DataExportLimiter Limiter { get; }

        public RecordedAudit Audit { get; } = new();

        public CountingUnitOfWork Saves { get; } = new();

        public Dictionary<string, byte[]> Stored { get; } = [];

        public PersonalDataSnapshot Snapshot { get; set; } = new(Data(), []);

        public Task<PersonalDataArchiveFile> ExportAsync(ICurrentUser user) =>
            new ExportMyDataHandler(user, this, new PersonalDataArchive(this, this, this), Limiter, Audit, Saves, Clock)
                .Handle(new ExportMyDataCommand(), CancellationToken.None);

        public Task<PersonalDataSnapshot?> ReadAsync(PersonalDataSubject subject, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult<PersonalDataSnapshot?>(Snapshot);

        Task<CrestFile?> IPlayerPhotoStorage.OpenReadAsync(string photoKey, CancellationToken cancellationToken) =>
            Task.FromResult(Stored.TryGetValue(photoKey, out var bytes) ? new CrestFile(new MemoryStream(bytes), "image/png") : null);

        Task<Stream?> IQualificationDocumentStorage.OpenReadAsync(string key, CancellationToken cancellationToken) => Open(key);

        Task<Stream?> IInjuryDocumentStorage.OpenReadAsync(string key, CancellationToken cancellationToken) => Open(key);

        private Task<Stream?> Open(string key) =>
            Task.FromResult<Stream?>(Stored.TryGetValue(key, out var bytes) ? new MemoryStream(bytes) : null);

        Task<string> IPlayerPhotoStorage.SaveAsync(Guid rosterEntryId, CrestImage image, CancellationToken cancellationToken) => throw new NotSupportedException();

        Task IPlayerPhotoStorage.DeleteAsync(string photoKey, CancellationToken cancellationToken) => throw new NotSupportedException();

        Task<string> IQualificationDocumentStorage.SaveAsync(Guid qualificationId, byte[] content, string contentType, CancellationToken cancellationToken) => throw new NotSupportedException();

        Task IQualificationDocumentStorage.DeleteAsync(string key, CancellationToken cancellationToken) => throw new NotSupportedException();

        Task<string> IInjuryDocumentStorage.SaveAsync(Guid injuryId, byte[] content, string contentType, CancellationToken cancellationToken) => throw new NotSupportedException();

        Task IInjuryDocumentStorage.DeleteAsync(string key, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
