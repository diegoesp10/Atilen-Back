using Atilen.Application.Abstractions.Coaches;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Clubs.ManageTeams;
using Atilen.Application.Coaches.Qualifications;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common;
using Atilen.Domain.Players;

namespace Atilen.Application.Tests.Qualifications;

// Titulaciones del cuerpo técnico (Diego, 10-12-2026): cada técnico (entrenador, fisio, segundo...) sube las suyas a su
// perfil, como en un currículum, con el documento si quiere; de entrada solo las ve él y decide cuáles son públicas y si
// enseña el documento.
internal sealed class QualificationFixture
{
    public static readonly byte[] Pdf = "%PDF-1.7\nLicencia UEFA B"u8.ToArray();
    public static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];

    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero));
    public Coach Abel { get; } = Coach.Register(Guid.NewGuid(), "Abel Pablo", DateTimeOffset.UtcNow);
    public Coach Fisio { get; } = Coach.Register(Guid.NewGuid(), "Covadonga Prieto", DateTimeOffset.UtcNow);
    public Player Pelayo { get; } = Player.Register(Guid.NewGuid(), "Pelayo Fernández", Position.Forward, null, DateTimeOffset.UtcNow);
    public MemoryQualifications Store { get; } = new();
    public Dictionary<string, byte[]> Files { get; } = [];

    public ICurrentUser AbelUser => new Account(CoachId: Abel.Id, UserId: Abel.UserId, Type: AccountType.Coach);
    public ICurrentUser FisioUser => new Account(CoachId: Fisio.Id, UserId: Fisio.UserId, Type: AccountType.Coach);
    public ICurrentUser PelayoUser => new Account(PlayerId: Pelayo.Id, UserId: Pelayo.UserId, Type: AccountType.Player);

    public AddQualificationHandler Add(ICurrentUser user) => new(user, Coaches, Store, Unit, Clock);
    public UpdateQualificationHandler Update(ICurrentUser user) => new(user, Coaches, Store, Unit, Clock);
    public DeleteQualificationHandler Delete(ICurrentUser user) => new(user, Coaches, Store, Storage, Unit);
    public UploadQualificationDocumentHandler Upload(ICurrentUser user) => new(user, Coaches, Store, Storage, Unit, Clock);
    public DeleteQualificationDocumentHandler RemoveDocument(ICurrentUser user) => new(user, Coaches, Store, Storage, Unit, Clock);
    public OpenQualificationDocumentHandler Open(ICurrentUser user) => new(user, Store, Storage);

    public static QualificationRequest Request(
        string title = "Licencia UEFA B", bool isPublic = false, bool showsDocument = false,
        QualificationKind kind = QualificationKind.CoachingLicense, int? startYear = 2021, int? endYear = 2022, bool inProgress = false) =>
        new(kind, title, "Escuela de Entrenadores de la FFPA, Oviedo", startYear, endYear, inProgress, null, isPublic, showsDocument);

    public async Task<CoachQualificationDto> AddAsync(ICurrentUser user, QualificationRequest request) =>
        (await Add(user).Handle(new AddQualificationCommand(request), default)).Single(q => q.Title == request.Title);

    public static UploadQualificationDocumentCommand Document(Guid qualificationId, byte[] content, string contentType, string fileName = "titulo.pdf") =>
        new(qualificationId, new CrestUpload(fileName, contentType, content.Length, new MemoryStream(content)));

    public static async Task<byte[]> ReadAsync(QualificationDocumentFile file)
    {
        using var read = new MemoryStream();
        await file.Content.CopyToAsync(read);
        return read.ToArray();
    }

    private ICoachStore Coaches => Stub<ICoachStore>((method, args) => method switch
    {
        nameof(ICoachStore.GetByUserIdAsync) => Task.FromResult(new[] { Abel, Fisio }.FirstOrDefault(c => c.UserId == (Guid)args![0]!)),
        _ => throw new NotSupportedException(method),
    });

    private IQualificationDocumentStorage Storage => new MemoryDocuments(Files);

    private static IUnitOfWork Unit => Stub<IUnitOfWork>((_, _) => Task.FromResult(1));

    internal sealed class MemoryQualifications : ICoachQualificationStore
    {
        public List<CoachQualification> All { get; } = [];

        public Task<CoachQualification?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(All.FirstOrDefault(q => q.Id == id));

        public Task<IReadOnlyList<CoachQualification>> GetByCoachAsync(Guid coachId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<CoachQualification>>(All.Where(q => q.CoachId == coachId).ToList());

        public Task<int> CountByCoachAsync(Guid coachId, CancellationToken cancellationToken = default) =>
            Task.FromResult(All.Count(q => q.CoachId == coachId));

        public void Add(CoachQualification qualification) => All.Add(qualification);

        public void Remove(CoachQualification qualification) => All.Remove(qualification);
    }

    private sealed class MemoryDocuments(Dictionary<string, byte[]> files) : IQualificationDocumentStorage
    {
        public Task<string> SaveAsync(Guid qualificationId, byte[] content, string contentType, CancellationToken cancellationToken)
        {
            var key = $"{qualificationId:N}-{Guid.NewGuid():N}";
            files[key] = content;
            return Task.FromResult(key);
        }

        public Task<Stream?> OpenReadAsync(string key, CancellationToken cancellationToken) =>
            Task.FromResult<Stream?>(files.TryGetValue(key, out var content) ? new MemoryStream(content) : null);

        public Task DeleteAsync(string key, CancellationToken cancellationToken)
        {
            files.Remove(key);
            return Task.CompletedTask;
        }
    }
}
