using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Clubs.Invitations;
using Atilen.Application.Common;
using Atilen.Application.Pilot;
using Atilen.Domain.Common;
using Atilen.Domain.Pilot;

namespace Atilen.Application.Tests;

// El formulario público para pedir el piloto y lo que hace con él la administración.
public class PilotRequestTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

    private static SubmitPilotRequestCommand Form(string email = "Coordinacion@Vallobin.es", string? website = null) => new(
        "CD Vallobín", "Marta Suárez", "Coordinadora", email, "600 000 000", "Infantil A y Cadete B", "Queremos probar el acta en el campo.", website);

    [Fact]
    public async Task A_request_is_kept_and_the_admin_hears_of_it_with_its_details()
    {
        var store = new InMemoryPilotRequests();
        var alerts = new RecordedAdminAlerts();

        Assert.True(await Submit(store, alerts).Handle(Form(), default));

        var request = Assert.Single(store.All);
        Assert.Equal(("CD Vallobín", "coordinacion@vallobin.es", PilotRequestStatus.New), (request.ClubName, request.Email, request.Status));
        var alert = Assert.Single(alerts.Raised);
        Assert.Equal(($"pilot-request:{request.Id}", "Atilen: CD Vallobín pide probar Atilen", "/jobs?apartado=invitations", false),
            (alert.Key, alert.Subject, alert.LinkPath, alert.Warning));
        Assert.Contains("Contacto: Marta Suárez (Coordinadora)", alert.Details);
        Assert.Contains("Correo: coordinacion@vallobin.es", alert.Details);
        Assert.Contains("Equipos: Infantil A y Cadete B", alert.Details);
    }

    [Fact]
    public async Task A_robot_and_the_same_person_sending_it_again_keep_nothing()
    {
        var store = new InMemoryPilotRequests();
        var alerts = new RecordedAdminAlerts();

        Assert.False(await Submit(store, alerts).Handle(Form(website: "https://spam.example"), default));
        Assert.True(await Submit(store, alerts).Handle(Form(), default));
        Assert.False(await Submit(store, alerts, Now.AddDays(29)).Handle(Form("coordinacion@vallobin.es"), default));
        // Pasado un mes, o con la anterior ya atendida, sí.
        Assert.True(await Submit(store, alerts, Now.AddDays(31)).Handle(Form(), default));

        Assert.Equal(2, store.All.Count);
        Assert.Equal(2, alerts.Raised.Count);
    }

    [Fact]
    public void The_form_asks_for_a_way_to_answer()
    {
        var validator = new SubmitPilotRequestValidator();

        Assert.True(validator.Validate(Form()).IsValid);
        Assert.False(validator.Validate(Form("no-es-un-correo")).IsValid);
        Assert.False(validator.Validate(Form() with { ClubName = " " }).IsValid);
        Assert.False(validator.Validate(Form() with { Phone = "llámame" }).IsValid);
        Assert.False(validator.Validate(Form() with { Message = new string('a', PilotRequest.MessageMaxLength + 1) }).IsValid);
    }

    [Fact]
    public async Task Contacted_or_discarded_but_invited_only_with_its_invitation()
    {
        var store = new InMemoryPilotRequests();
        var request = store.Seed();
        var alerts = new RecordedAdminAlerts();
        var handler = new ChangePilotRequestStatusHandler(store, alerts, new CountingUnitOfWork(), new FakeTimeProvider(Now));

        var contacted = await handler.Handle(new ChangePilotRequestStatusCommand(request.Id, PilotRequestStatus.Contacted), default);
        Assert.Equal((PilotRequestStatus.Contacted, Now), (contacted.Status, contacted.HandledAt));
        Assert.Empty(alerts.Resolved);

        await handler.Handle(new ChangePilotRequestStatusCommand(request.Id, PilotRequestStatus.Discarded), default);
        Assert.Equal([$"pilot-request:{request.Id}"], alerts.Resolved);

        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(new ChangePilotRequestStatusCommand(request.Id, PilotRequestStatus.Invited), default));
        await Assert.ThrowsAsync<NotFoundException>(() => handler.Handle(new ChangePilotRequestStatusCommand(Guid.NewGuid(), PilotRequestStatus.New), default));
    }

    [Fact]
    public async Task Inviting_creates_the_usual_invitation_for_the_chosen_team_and_it_cannot_change_afterwards()
    {
        var store = new InMemoryPilotRequests();
        var request = store.Seed();
        var teamId = Guid.NewGuid();
        CreateClubInvitationCommand? asked = null;
        var invitationId = Guid.NewGuid();
        var create = Stub<ICommandHandler<CreateClubInvitationCommand, ClubInvitationDto>>((_, args) =>
        {
            asked = (CreateClubInvitationCommand)args![0]!;
            return Task.FromResult(new ClubInvitationDto(invitationId, "ABCDE12345", asked.Note, asked.TeamId, "available", Now, null, null, null, null));
        });
        var alerts = new RecordedAdminAlerts();
        var handler = new InvitePilotRequestHandler(store, create, alerts, new CountingUnitOfWork(), new FakeTimeProvider(Now));

        var invited = await handler.Handle(new InvitePilotRequestCommand(request.Id, teamId, 30), default);

        Assert.Equal(new CreateClubInvitationCommand("CD Vallobín", 30, teamId), asked);
        Assert.Equal((PilotRequestStatus.Invited, invitationId, "ABCDE12345"), (invited.Status, invited.InvitationId, invited.InvitationCode));
        Assert.Equal([$"pilot-request:{request.Id}"], alerts.Resolved);
        await Assert.ThrowsAsync<ConflictException>(() => handler.Handle(new InvitePilotRequestCommand(request.Id, teamId, null), default));
        Assert.Throws<DomainException>(() => request.ChangeStatus(PilotRequestStatus.New, Now));
    }

    private static SubmitPilotRequestHandler Submit(InMemoryPilotRequests store, RecordedAdminAlerts alerts, DateTimeOffset? at = null) =>
        new(store, alerts, new CountingUnitOfWork(), new FakeTimeProvider(at ?? Now));

    private sealed class InMemoryPilotRequests : IPilotRequestStore
    {
        public List<PilotRequest> All { get; } = [];

        public PilotRequest Seed()
        {
            var request = PilotRequest.Submit("CD Vallobín", "Marta Suárez", null, "marta@vallobin.es", null, null, null, Now.AddDays(-1));
            All.Add(request);
            return request;
        }

        public Task<PilotRequest?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(All.FirstOrDefault(r => r.Id == id));
        public Task<IReadOnlyList<PilotRequest>> GetAllAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<PilotRequest>>(All);
        public Task<bool> HasOpenSinceAsync(string email, DateTimeOffset since, CancellationToken cancellationToken = default) =>
            Task.FromResult(All.Any(r => r.Email == email && r.CreatedAt >= since && r.IsOpen));
        public void Add(PilotRequest request) => All.Add(request);
        public Task<int> PurgeBeforeAsync(DateTimeOffset before, CancellationToken cancellationToken = default) => Task.FromResult(All.RemoveAll(r => (r.HandledAt ?? r.CreatedAt) < before));
    }
}
