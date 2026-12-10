using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Audit;
using Atilen.Application.Privacy.Retention;
using Atilen.Domain.Audit;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Players;

namespace Atilen.Application.Tests.Audit;

// El registro de actividad: quién sale como autor, cuánto se guarda cada cosa, cómo se busca y cuándo se borra.
public class AuditLogTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly Club _club = Club.Register(Guid.NewGuid(), "CD Vallobín", Now);
    private readonly Coach _coach = Coach.Register(Guid.NewGuid(), "Ana López", Now);
    private readonly Player _player = Player.Register(Guid.NewGuid(), "Pelayo Suárez", Position.Forward, null, Now);
    private readonly List<AuditEntry> _stored = [];

    [Fact]
    public void Each_entry_is_kept_two_years_and_the_deletions_five()
    {
        var actor = AuditActor.System("Atilen");

        var payment = AuditEntry.Record(AuditAction.LicensePaid, actor, "Renovación cobrada", null, null, Now);
        var deletion = AuditEntry.Record(AuditAction.AccountDeleted, actor, "Cuenta borrada", null, null, Now);

        Assert.Equal(Now.AddDays(731), payment.RetainUntil);
        Assert.Equal(Now.AddDays(1827), deletion.RetainUntil);
        Assert.All(
            [AuditAction.DeletionRequested, AuditAction.DeletionCancelled, AuditAction.AccountDeleted],
            action => Assert.Equal(AuditEntry.DeletionRetention, AuditEntry.RetentionOf(action)));
    }

    [Fact]
    public void Long_texts_are_cut_with_an_ellipsis_and_a_blank_detail_is_left_out()
    {
        var entry = AuditEntry.Record(
            AuditAction.AdminChange, new AuditActor(AuditActorKind.Admin, null, "  Administración  "), new string('a', 600), null, "   ", Now);

        Assert.Equal("Administración", entry.ActorName);
        Assert.Equal(AuditEntry.MaxSummary, entry.Summary.Length);
        Assert.EndsWith("…", entry.Summary);
        Assert.Null(entry.Detail);
    }

    [Fact]
    public async Task The_author_is_whoever_calls_and_a_club_account_brings_its_club()
    {
        await Log(new Account(Admin: true, UserId: Guid.NewGuid())).RecordAsync(AuditAction.AdminChange, "Liga corregida");
        await Log(new Account(ClubId: _club.Id, UserId: _club.UserId)).RecordAsync(AuditAction.PassPricesChanged, "Precios");
        await Log(new Account(CoachId: _coach.Id, UserId: _coach.UserId)).RecordAsync(AuditAction.PassGiven, "Pase", _club.Id);
        await Log(new Account(PlayerId: _player.Id, UserId: _player.UserId)).RecordAsync(AuditAction.PasswordChanged, "Contraseña");
        await Log(new Anonymous()).RecordAsync(AuditAction.LicensePaid, "Renovación");

        Assert.Equal(
            [
                (AuditActorKind.Admin, AuditLog.AdminName, (Guid?)null),
                (AuditActorKind.Club, _club.Name, _club.Id),
                (AuditActorKind.Coach, _coach.DisplayName, _club.Id),
                (AuditActorKind.Player, _player.DisplayName, null),
                (AuditActorKind.System, AuditLog.PlatformName, null),
            ],
            _stored.Select(e => (e.ActorKind, e.ActorName, e.ClubId)));
        Assert.All(_stored, e => Assert.Equal(Now, e.OccurredAt));
    }

    [Fact]
    public async Task Without_a_session_the_account_is_found_by_its_user()
    {
        var log = Log(new Anonymous());

        await log.RecordForAccountAsync(_player.UserId, AuditAction.PasswordReset, "Contraseña nueva");
        await log.RecordForAccountAsync(_club.UserId, AuditAction.PasswordReset, "Contraseña nueva");
        await log.RecordForAccountAsync(Guid.NewGuid(), AuditAction.PasswordReset, "Contraseña nueva");

        Assert.Equal(
            [
                (AuditActorKind.Player, _player.DisplayName, (Guid?)null),
                (AuditActorKind.Club, _club.Name, _club.Id),
                (AuditActorKind.System, "Cuenta sin perfil", null),
            ],
            _stored.Select(e => (e.ActorKind, e.ActorName, e.ClubId)));
    }

    [Fact]
    public async Task Only_the_admin_leaves_admin_changes()
    {
        var audit = new RecordedAudit();
        var saves = new CountingUnitOfWork();
        var adminId = Guid.NewGuid();
        var command = new RecordAdminChangeCommand("Recalcular la clasificación", "POST /api/admin/leagues/recalculate?season=2026");

        Assert.False(await new RecordAdminChangeHandler(new Account(ClubId: _club.Id), audit, saves).Handle(command, default));
        Assert.True(await new RecordAdminChangeHandler(new Account(Admin: true, UserId: adminId), audit, saves).Handle(command, default));

        var entry = Assert.Single(audit.Entries);
        Assert.Equal(
            (AuditAction.AdminChange, AuditActorKind.Admin, (Guid?)adminId, command.Summary, (string?)command.Detail),
            (entry.Action, entry.ActorKind, entry.ActorUserId, entry.Summary, entry.Detail));
        Assert.Equal(1, saves.Saves);
    }

    [Fact]
    public async Task The_search_takes_whole_days_in_spanish_time_and_names_the_clubs()
    {
        AuditFilter? filter = null;
        (int Skip, int Take)? window = null;
        var entry = AuditEntry.Record(AuditAction.PassGiven, AuditActor.System("Atilen"), "Pase", _club.Id, null, Now);
        var reports = Stub<IAuditReports>((method, args) =>
        {
            switch (method)
            {
                case nameof(IAuditReports.SearchAsync):
                    filter = (AuditFilter)args![0]!;
                    window = ((int)args[1]!, (int)args[2]!);
                    return Task.FromResult(new AuditPage([entry], 41));
                case nameof(IAuditReports.ClubIdsAsync):
                    return Task.FromResult<IReadOnlyList<Guid>>([_club.Id]);
                default:
                    throw new NotSupportedException(method);
            }
        });
        var clubs = Stub<IClubStore>((method, _) => method == nameof(IClubStore.GetByIdsAsync)
            ? Task.FromResult<IReadOnlyList<Club>>([_club])
            : throw new NotSupportedException(method));

        var log = await new GetAuditLogHandler(reports, clubs).Handle(
            new GetAuditLogQuery(new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 1), Search: "  pase  ", Page: 3, PageSize: 20), default);

        // En verano España va dos horas por delante: el 1 de julio entero va de las 22:00 del 30 de junio a las 22:00 del 1.
        Assert.Equal(new DateTimeOffset(2026, 6, 30, 22, 0, 0, TimeSpan.Zero), filter!.From);
        Assert.Equal(new DateTimeOffset(2026, 7, 1, 22, 0, 0, TimeSpan.Zero), filter.To);
        Assert.Equal("pase", filter.Search);
        Assert.Equal((40, 20), window);
        Assert.Equal((41, 3, 20), (log.Total, log.Page, log.PageSize));
        var row = Assert.Single(log.Entries);
        Assert.Equal((_club.Name, "Pase dado", "Plataforma"), (row.ClubName, row.ActionLabel, row.ActorKindLabel));
        Assert.Equal([new AuditClubDto(_club.Id, _club.Name)], log.Clubs);
        Assert.Equal(AuditTexts.All.Count(), log.Actions.Count);
    }

    [Theory]
    [InlineData(0, 50, null, null)]
    [InlineData(1, 201, null, null)]
    [InlineData(1, 50, "2026-07-02", "2026-07-01")]
    public void A_wrong_page_or_dates_backwards_are_refused(int page, int pageSize, string? from, string? to)
    {
        var query = new GetAuditLogQuery(
            from is null ? null : DateOnly.Parse(from, System.Globalization.CultureInfo.InvariantCulture),
            to is null ? null : DateOnly.Parse(to, System.Globalization.CultureInfo.InvariantCulture),
            Page: page, PageSize: pageSize);

        Assert.False(new GetAuditLogValidator().Validate(query).IsValid);
    }

    [Fact]
    public async Task The_daily_job_purges_what_has_reached_its_deadline()
    {
        DateTimeOffset? purgedAt = null;
        var store = Stub<IAuditStore>((method, args) =>
        {
            if (method != nameof(IAuditStore.PurgeExpiredAsync)) throw new NotSupportedException(method);
            purgedAt = (DateTimeOffset)args![0]!;
            return Task.FromResult(3);
        });

        var applied = await new ApplyDataRetentionHandler(store, new FakeTimeProvider(Now)).Handle(new ApplyDataRetentionCommand(), default);

        Assert.Equal((3, (DateTimeOffset?)Now), (applied.AuditEntriesPurged, purgedAt));
    }

    private AuditLog Log(ICurrentUser user) => new(
        user,
        Stub<IAuditStore>((method, args) => method == nameof(IAuditStore.Add) ? Keep((AuditEntry)args![0]!) : throw new NotSupportedException(method)),
        Stub<IClubStore>((method, args) => method switch
        {
            nameof(IClubStore.GetByIdAsync) => Task.FromResult((Guid)args![0]! == _club.Id ? _club : null),
            nameof(IClubStore.GetByUserIdAsync) => Task.FromResult((Guid)args![0]! == _club.UserId ? _club : null),
            _ => throw new NotSupportedException(method),
        }),
        Stub<ICoachStore>((method, args) => method switch
        {
            nameof(ICoachStore.GetByIdAsync) => Task.FromResult((Guid)args![0]! == _coach.Id ? _coach : null),
            nameof(ICoachStore.GetByUserIdAsync) => Task.FromResult((Guid)args![0]! == _coach.UserId ? _coach : null),
            _ => throw new NotSupportedException(method),
        }),
        Stub<IPlayerStore>((method, args) => method switch
        {
            nameof(IPlayerStore.GetByIdAsync) => Task.FromResult((Guid)args![0]! == _player.Id ? _player : null),
            nameof(IPlayerStore.GetByUserIdAsync) => Task.FromResult((Guid)args![0]! == _player.UserId ? _player : null),
            _ => throw new NotSupportedException(method),
        }),
        new FakeTimeProvider(Now));

    private object? Keep(AuditEntry entry)
    {
        _stored.Add(entry);
        return null;
    }
}
