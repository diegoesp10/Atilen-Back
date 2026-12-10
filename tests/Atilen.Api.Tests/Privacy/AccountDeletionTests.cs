using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Atilen.Api.Tests.Support;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Privacy.Deletion;
using Atilen.Application.Privacy.Retention;
using Atilen.Domain.Audit;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Competitions;
using Atilen.Domain.Follows;
using Atilen.Domain.Matches;
using Atilen.Domain.Passes;
using Atilen.Domain.Players;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using Atilen.Domain.Trainings;
using Atilen.Infrastructure.Identity;
using Atilen.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Atilen.Api.Tests.Privacy;

public sealed class AccountDeletionFixture : IAsyncLifetime
{
    public ApiHost Host { get; } = new();

    public async Task InitializeAsync() => await ((IAsyncLifetime)Host).InitializeAsync();

    public Task DisposeAsync() => ((IAsyncLifetime)Host).DisposeAsync();
}

// «Darme de baja» de punta a punta sobre la base de verdad: la cuenta deja de poder usarse al pedirla, se cancela entrando
// con la contraseña y, al cumplirse los 30 días, se borra como dice docs/datos-personales.md. Cada prueba siembra su
// propio club, para no tocar lo de las demás.
public class AccountDeletionTests(AccountDeletionFixture fixture) : IClassFixture<AccountDeletionFixture>
{
    private const string Password = "Baja-2026!pruebas";

    [SqlServerFact]
    public async Task A_requested_deletion_closes_the_account_until_it_is_cancelled()
    {
        var club = await SeedClubAsync("cancela");
        using var client = fixture.Host.CreateClient();
        var token = await LoginAsync(client, club.PlayerEmail);

        using (var wrong = await PostAsync(client, "/api/auth/deletion", new { password = "otra-cosa" }, token))
            Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);

        using (var requested = await PostAsync(client, "/api/auth/deletion", new { password = Password }, token))
        {
            Assert.Equal(HttpStatusCode.OK, requested.StatusCode);
            var dueAt = (await requested.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("dueAt").GetDateTimeOffset();
            Assert.InRange(dueAt, DateTimeOffset.UtcNow.AddDays(29), DateTimeOffset.UtcNow.AddDays(31));
        }

        // El token de antes ya no vale y no se puede entrar: el login dice hasta cuándo se puede cancelar.
        using (var me = await GetAsync(client, "/api/auth/me", token))
            Assert.Equal(HttpStatusCode.NoContent, me.StatusCode);
        using (var login = await PostAsync(client, "/api/auth/login", new { email = club.PlayerEmail, password = Password }))
        {
            Assert.Equal(HttpStatusCode.Conflict, login.StatusCode);
            Assert.Equal("privacy.deletion_pending", (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        }

        using (var wrong = await PostAsync(client, "/api/auth/deletion/cancel", new { email = club.PlayerEmail, password = "otra-cosa" }))
            Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        string fresh;
        using (var cancelled = await PostAsync(client, "/api/auth/deletion/cancel", new { email = club.PlayerEmail, password = Password }))
        {
            Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
            fresh = (await cancelled.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;
        }

        using (var me = await GetAsync(client, "/api/auth/me", fresh))
            Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        using (var again = await PostAsync(client, "/api/auth/deletion/cancel", new { email = club.PlayerEmail, password = Password }))
            Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        await LoginAsync(client, club.PlayerEmail);

        await using var scope = fixture.Host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var actions = await db.AuditEntries.Where(e => e.ActorUserId == club.PlayerUserId).Select(e => e.Action).ToListAsync();
        Assert.Contains(AuditAction.DeletionRequested, actions);
        Assert.Contains(AuditAction.DeletionCancelled, actions);
    }

    [SqlServerFact]
    public async Task A_due_player_deletion_keeps_the_squad_history_and_frees_the_email()
    {
        var club = await SeedClubAsync("jugador");
        await RequestDeletionAsync(club.PlayerEmail);

        Assert.True(await CompleteDueDeletionsAsync(club.PlayerUserId));

        await using var scope = fixture.Host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var player = await db.Players.AsNoTracking().SingleAsync(p => p.Id == club.PlayerId);
        Assert.Equal((Player.DeletedName, (DateOnly?)null), (player.DisplayName, player.BirthDate));
        Assert.True(player.IsDeleted);

        // En la plantilla sigue su ficha, «De baja» y sin cuenta; sus lesiones y su seguimiento ya no están.
        var entry = await db.SquadPlayers.AsNoTracking().SingleAsync(p => p.Id == club.LinkedSquadPlayerId);
        Assert.Equal(($"Jugador {club.Name}", SquadPlayerStatus.Left, (Guid?)null), (entry.FullName, entry.Status, entry.PlayerId));
        Assert.False(await db.PlayerInjuries.AnyAsync(i => i.SquadPlayerId == club.LinkedSquadPlayerId));
        Assert.False(await db.Follows.AnyAsync(f => f.PlayerId == club.PlayerId));

        // La cuenta de Identity ya no está: el correo vuelve a estar libre.
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.Null(await users.FindByEmailAsync(club.PlayerEmail));
        var identity = scope.ServiceProvider.GetRequiredService<IIdentityService>();
        await identity.CreateUserAsync(club.PlayerEmail, Password, default);

        var deletion = await db.AccountDeletions.AsNoTracking().SingleAsync(d => d.UserId == club.PlayerUserId);
        Assert.NotNull(deletion.CompletedAt);
        Assert.True(await db.AuditEntries.AnyAsync(e => e.Action == AuditAction.AccountDeleted && e.Detail == $"Baja {deletion.Id}"));
    }

    [SqlServerFact]
    public async Task A_due_coach_deletion_leaves_what_he_wrote_in_the_squad_under_a_neutral_name()
    {
        var club = await SeedClubAsync("tecnico");
        await RequestDeletionAsync(club.CoachEmail);

        Assert.True(await CompleteDueDeletionsAsync(club.CoachUserId));

        await using var scope = fixture.Host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var coach = await db.Coaches.AsNoTracking().SingleAsync(c => c.Id == club.CoachId);
        Assert.Equal(Coach.DeletedName, coach.DisplayName);

        // Sale del cuerpo técnico; su biblioteca y sus títulos se borran; la lesión que anotó sigue en la plantilla.
        var squad = await db.Squads.AsNoTracking().SingleAsync(s => s.Id == club.SquadId);
        Assert.False(squad.IsStaff(club.CoachId, SquadToday()));
        Assert.False(await db.Exercises.AnyAsync(e => e.CoachId == club.CoachId));
        Assert.False(await db.CoachQualifications.AnyAsync(q => q.CoachId == club.CoachId));
        Assert.True(await db.PlayerInjuries.AnyAsync(i => i.RecordedByCoachId == club.CoachId));
        Assert.Null(await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByEmailAsync(club.CoachEmail));
    }

    [SqlServerFact]
    public async Task A_due_club_deletion_closes_its_squads_until_the_club_comes_back()
    {
        var club = await SeedClubAsync("club");
        await RequestDeletionAsync(club.ClubEmail);

        Assert.True(await CompleteDueDeletionsAsync(club.ClubUserId));

        await using (var scope = fixture.Host.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var closed = await db.Clubs.AsNoTracking().SingleAsync(c => c.Id == club.ClubId);
            Assert.True(closed.IsClosed);
            Assert.Empty(closed.Teams);
            var squad = await db.Squads.AsNoTracking().SingleAsync(s => s.Id == club.SquadId);
            Assert.True(squad.IsClosed);
            Assert.False(squad.IsStaff(club.CoachId, SquadToday()));
        }

        // El jugador ya no ve su plantilla.
        using var client = fixture.Host.CreateClient();
        var playerToken = await LoginAsync(client, club.PlayerEmail);
        using (var squad = await GetAsync(client, $"/api/squads/{club.SquadId}", playerToken))
            Assert.True(squad.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound, $"La plantilla cerrada responde {(int)squad.StatusCode}");

        // El club vuelve con otra cuenta: recupera su equipo y su plantilla, con el jugador dentro.
        using (var register = await PostAsync(client, "/api/auth/register", new
        {
            email = $"vuelve-{club.Key}@baja.test",
            password = Password,
            confirmPassword = Password,
            displayName = club.Name,
            accountType = "Club",
        }))
        {
            Assert.True(register.IsSuccessStatusCode, $"El club no vuelve: {(int)register.StatusCode} {await register.Content.ReadAsStringAsync()}");
        }

        await using (var scope = fixture.Host.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var squad = await db.Squads.AsNoTracking().SingleAsync(s => s.Id == club.SquadId);
            Assert.False(squad.IsClosed);
            Assert.True(squad.IsMember(club.PlayerId));
        }
    }

    // Un año después de cerrarse, el trabajo de los plazos borra la plantilla con lo suyo (por los casos de uso y el registro
    // de dependencias de la API); la pasada de golpe corre entera contra la base.
    [SqlServerFact]
    public async Task A_squad_closed_for_a_year_is_purged_by_the_daily_job()
    {
        var club = await SeedClubAsync("purga");
        await RequestDeletionAsync(club.ClubEmail);
        Assert.True(await CompleteDueDeletionsAsync(club.ClubUserId));

        await using (var scope = fixture.Host.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var yearAgo = DateTimeOffset.UtcNow.AddDays(-370);
            await db.Squads.Where(s => s.Id == club.SquadId).ExecuteUpdateAsync(set => set.SetProperty(s => s.ClosedAt, yearAgo));
            await db.Clubs.Where(c => c.Id == club.ClubId).ExecuteUpdateAsync(set => set.SetProperty(c => c.ClosedAt, yearAgo));
        }

        await using (var scope = fixture.Host.Services.CreateAsyncScope())
        {
            var expired = await scope.ServiceProvider.GetRequiredService<IQueryHandler<ListExpiredClosedSquadsQuery, IReadOnlyList<Guid>>>()
                .Handle(new ListExpiredClosedSquadsQuery(50), default);
            Assert.Contains(club.SquadId, expired);
        }

        await using (var scope = fixture.Host.Services.CreateAsyncScope())
        {
            Assert.True(await scope.ServiceProvider.GetRequiredService<ICommandHandler<PurgeClosedSquadCommand, bool>>()
                .Handle(new PurgeClosedSquadCommand(club.SquadId), default));
        }

        await using (var scope = fixture.Host.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ICommandHandler<ApplyDataRetentionCommand, DataRetentionApplied>>()
                .Handle(new ApplyDataRetentionCommand(), default);

            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.False(await db.Squads.AnyAsync(s => s.Id == club.SquadId));
            Assert.False(await db.SquadPlayers.AnyAsync(p => p.SquadId == club.SquadId));
            Assert.False(await db.PlayerInjuries.AnyAsync(i => i.SquadId == club.SquadId));
            // El club, cerrado y sin plantillas, sigue: por si vuelve a por sus equipos, y por sus compras y cobros.
            Assert.True(await db.Clubs.AnyAsync(c => c.Id == club.ClubId));
        }
    }

    // Antes de irse, el club cobra lo suyo: con un cobro de camino al banco o con saldo sin pedir, la baja espera.
    [SqlServerFact]
    public async Task A_club_with_money_pending_cannot_leave_yet()
    {
        var club = await SeedClubAsync("saldo");
        ClubPayout payout;
        await using (var scope = fixture.Host.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var now = DateTimeOffset.UtcNow;
            var account = ClubPayoutAccount.Open(club.ClubId, "mock", $"acct_{club.Key}", now);
            account.Update(PayoutAccountStatus.Active, "1234", now);
            payout = ClubPayout.Request(account, 2_500, "EUR", club.ClubUserId, club.Name, automatic: false, now);
            db.AddRange(account, payout);
            await db.SaveChangesAsync();
        }

        using var client = fixture.Host.CreateClient();
        var token = await LoginAsync(client, club.ClubEmail);
        Assert.Equal("privacy.deletion_payout_open", await RefusedCodeAsync(client, token));

        await using (var scope = fixture.Host.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var failed = await db.ClubPayouts.SingleAsync(p => p.Id == payout.Id);
            failed.MarkFailed("Cuenta cerrada", DateTimeOffset.UtcNow);
            db.PassTransactions.Add(PassTransaction.ForReturnedPayout(failed, club.Name, "Cobro devuelto", DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();
        }

        Assert.Equal("privacy.deletion_balance", await RefusedCodeAsync(client, token));
        await LoginAsync(client, club.ClubEmail);
    }

    // ------------------------------------------------------------ apoyo

    private static async Task<string?> RefusedCodeAsync(HttpClient client, string token)
    {
        using var response = await PostAsync(client, "/api/auth/deletion", new { password = Password }, token);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString();
    }

    private sealed record SeededClub(
        string Key, string Name, Guid ClubId, Guid ClubUserId, string ClubEmail, Guid CoachId, Guid CoachUserId, string CoachEmail,
        Guid PlayerId, Guid PlayerUserId, string PlayerEmail, Guid SquadId, Guid LinkedSquadPlayerId);

    // Un club con su equipo en la liga actual, su plantilla con el primer entrenador y un jugador con cuenta, una lesión del
    // jugador que anotó el técnico, un seguimiento del jugador, y un ejercicio y un título del técnico.
    private async Task<SeededClub> SeedClubAsync(string key)
    {
        var now = DateTimeOffset.UtcNow;
        var name = $"CD Baja {char.ToUpperInvariant(key[0])}{key[1..]}";
        await using var scope = fixture.Host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var identity = scope.ServiceProvider.GetRequiredService<IIdentityService>();

        async Task<Guid> UserAsync(string email)
        {
            var userId = await identity.CreateUserAsync(email, Password, default);
            await identity.ConfirmUserAsync(userId, default);
            return userId;
        }

        var season = await CurrentSeasonAsync(db, now);
        var team = Team.Create(name, $"BJ{key[..3].ToUpperInvariant()}", null);
        var rival = Team.Create($"Rival de {name}", $"RB{key[..3].ToUpperInvariant()}", null);
        var match = Match.Schedule(season, 1, team.Id, rival.Id, now.AddDays(5), "Campo de las pruebas", null);

        var clubEmail = $"club-{key}@baja.test";
        var coachEmail = $"tecnico-{key}@baja.test";
        var playerEmail = $"jugador-{key}@baja.test";
        var clubUser = await UserAsync(clubEmail);
        var coachUser = await UserAsync(coachEmail);
        var playerUser = await UserAsync(playerEmail);
        var club = Club.Register(clubUser, name, now);
        club.AddTeam(team.Id, now);
        var coach = Coach.Register(coachUser, $"Técnico {name}", now);
        var player = Player.Register(playerUser, $"Jugador {name}", Position.Forward, new DateOnly(1999, 3, 2), now);

        var squad = Squad.Create(team.Id, season, coach.Id, now);
        var entry = squad.LinkPlayer(squad.AddPlayer($"Jugador {name}", Position.Forward, 9, null, now).Id, player.Id);
        var type = InjuryTypeDefinition.Create($"baja-{key}", $"Lesión de prueba {key}", 7, 0, now);
        var injury = PlayerInjury.Create(squad, entry, SquadEditor.Coach(coach.Id), type, "Golpe", SpainToday(now).AddDays(-3), null, now);
        var follow = Follow.Team(FollowOwner.ForPlayer(player.Id), rival.Id, null, now);
        var exercise = Exercise.CreatePersonal(coach.Id, "Rondo", ExerciseType.Technical, 15, null, null, now);
        var qualification = CoachQualification.Create(coach.Id, new QualificationEntry(QualificationKind.CoachingLicense, "UEFA B", null, 2019, 2020, false, null),
            new QualificationVisibility(false, false), now);

        db.AddRange(type, team, rival, match, club, coach, player, squad, injury, follow, exercise, qualification);
        await db.SaveChangesAsync();
        scope.ServiceProvider.GetRequiredService<PublicDataCache>().Invalidate();

        return new SeededClub(key, name, club.Id, clubUser, clubEmail, coach.Id, coachUser, coachEmail, player.Id, playerUser, playerEmail, squad.Id, entry.Id);
    }

    private static async Task<Guid> CurrentSeasonAsync(AppDbContext db, DateTimeOffset now)
    {
        if (await db.Competitions.SelectMany(c => c.Seasons).Select(s => (Guid?)s.Id).FirstOrDefaultAsync() is { } existing) return existing;

        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var startsOn = new DateOnly(today.Month >= 8 ? today.Year : today.Year - 1, 8, 1);
        var label = $"{startsOn.Year}/{startsOn.Year + 1}";
        var year = SeasonYear.Create(label, startsOn, startsOn.AddYears(1).AddDays(-1));
        SeasonYear.MarkCurrent([year], year.Id);
        var competition = Competition.Create("Liga de la baja", "Primera", CompetitionLevel.Regional, 1, null, "Asturias", null);
        var season = competition.AddSeason(label, year.StartsOn, year.EndsOn, null, year.Id);
        competition.MarkCurrent(season.Id);
        db.AddRange(year, competition);
        return season.Id;
    }

    private async Task RequestDeletionAsync(string email)
    {
        using var client = fixture.Host.CreateClient();
        var token = await LoginAsync(client, email);
        using var response = await PostAsync(client, "/api/auth/deletion", new { password = Password }, token);
        Assert.True(response.IsSuccessStatusCode, $"No se pide la baja de {email}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
    }

    // Como el trabajo de los plazos pasados los 30 días: la baja se adelanta y se cumple en su propio ámbito.
    private async Task<bool> CompleteDueDeletionsAsync(Guid userId)
    {
        Guid deletionId;
        await using (var scope = fixture.Host.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.AccountDeletions.Where(d => d.UserId == userId && d.CompletedAt == null && d.CancelledAt == null)
                .ExecuteUpdateAsync(set => set.SetProperty(d => d.DueAt, DateTimeOffset.UtcNow.AddMinutes(-1)));
            deletionId = await db.AccountDeletions.Where(d => d.UserId == userId).Select(d => d.Id).SingleAsync();
        }

        await using (var scope = fixture.Host.Services.CreateAsyncScope())
        {
            var due = await scope.ServiceProvider.GetRequiredService<IQueryHandler<ListDueAccountDeletionsQuery, IReadOnlyList<Guid>>>()
                .Handle(new ListDueAccountDeletionsQuery(50), default);
            Assert.Contains(deletionId, due);
        }

        await using (var scope = fixture.Host.Services.CreateAsyncScope())
        {
            return await scope.ServiceProvider.GetRequiredService<ICommandHandler<CompleteAccountDeletionCommand, bool>>()
                .Handle(new CompleteAccountDeletionCommand(deletionId), default);
        }
    }

    private static DateOnly SpainToday(DateTimeOffset now) => Atilen.Domain.Common.SpainTime.Today(now);

    private static DateOnly SquadToday() => SpainToday(DateTimeOffset.UtcNow);

    private static async Task<string> LoginAsync(HttpClient client, string email)
    {
        using var response = await PostAsync(client, "/api/auth/login", new { email, password = Password, rememberMe = false });
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"No entra {email}: {(int)response.StatusCode} {body}");
        return JsonDocument.Parse(body).RootElement.GetProperty("accessToken").GetString()!;
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string path, object body, string? token = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client.SendAsync(request);
    }

    private static Task<HttpResponseMessage> GetAsync(HttpClient client, string path, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client.SendAsync(request);
    }
}
