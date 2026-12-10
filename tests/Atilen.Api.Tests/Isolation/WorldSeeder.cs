using System.Net.Http.Json;
using System.Text.Json;
using Atilen.Api.Tests.Support;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Common;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Competitions;
using Atilen.Domain.Matches;
using Atilen.Domain.MatchReports;
using Atilen.Domain.OfficialSheets;
using Atilen.Domain.Players;
using Atilen.Domain.Referees;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using Atilen.Domain.Videos;
using Atilen.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Atilen.Api.Tests.Isolation;

// Siembra los dos clubes en la base con las fábricas del dominio (como quedarían tras darse de alta, verificarse y abrir
// la plantilla) y entra por la API con cada cuenta.
internal static class WorldSeeder
{
    public const string Password = "Aislamiento-2026!pruebas";

    public static async Task<World> SeedAsync(ApiHost host)
    {
        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var startsOn = new DateOnly(today.Month >= 8 ? today.Year : today.Year - 1, 8, 1);
        var label = $"{startsOn.Year}/{startsOn.Year + 1}";

        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var identity = scope.ServiceProvider.GetRequiredService<IIdentityService>();

        var year = SeasonYear.Create(label, startsOn, startsOn.AddYears(1).AddDays(-1));
        SeasonYear.MarkCurrent([year], year.Id);
        var competition = Competition.Create("Liga de las pruebas", "Primera", CompetitionLevel.Regional, 1, null, "Asturias", null);
        var season = competition.AddSeason(label, year.StartsOn, year.EndsOn, null, year.Id);
        competition.MarkCurrent(season.Id);
        db.AddRange(year, competition);

        async Task<Guid> UserAsync(string email)
        {
            var userId = await identity.CreateUserAsync(email, Password, default);
            await identity.ConfirmUserAsync(userId, default);
            return userId;
        }

        async Task<Side> SideAsync(string name, int matchday)
        {
            var key = name.ToLowerInvariant();
            // El catálogo de clubes agrupa los equipos por nombre y lee una letra suelta como filial («CD Lealtad B»): cada
            // club, un nombre suyo.
            var clubName = ClubNames[name];
            var team = Team.Create(clubName, $"CL{name}", null);
            var rival = Team.Create($"Rival sin club de {name}", $"RV{name}", null);
            var club = Club.Register(await UserAsync($"club-{key}@aislamiento.test"), clubName, now);
            club.Verify(now);
            club.AddTeam(team.Id, now);
            // Un segundo equipo del club, sin plantilla: para abrirla, quitar el equipo y lo demás que no se puede deshacer.
            var second = Team.Create($"{clubName} B", $"FL{name}", null);
            club.AddTeam(second.Id, now);
            var coach = Coach.Register(await UserAsync($"tecnico-{key}@aislamiento.test"), $"Técnico {name}", now);
            coach.Verify(now);
            var player = Player.Register(await UserAsync($"jugador-{key}@aislamiento.test"), $"Jugador {name}", Position.Forward, null, now);
            player.Verify(now);

            var squad = Squad.Create(team.Id, season.Id, coach.Id, now);
            var linked = squad.LinkPlayer(squad.AddPlayer($"Jugador {name}", Position.Forward, 9, null, now).Id, player.Id);
            var unlinked = squad.AddPlayer($"Portero {name}", Position.Goalkeeper, 1, null, now);
            var entry = RosterEntry.Create(team.Id, season.Id, $"Federado {name}", Position.Defender, null, now);

            var played = Match.Schedule(season.Id, matchday, team.Id, rival.Id, now.AddDays(-3), "Campo de las pruebas", null);
            played.RecordResult(2, 1, now.AddDays(-3).AddHours(2));
            var upcoming = Match.Schedule(season.Id, matchday + 1, rival.Id, team.Id, now.AddDays(4), "Campo del rival", null);
            // La liga de un equipo sale de su clasificación o de sus partidos.
            var secondMatch = Match.Schedule(season.Id, matchday + 10, second.Id, rival.Id, now.AddDays(12), "Campo de la filial", null);

            // Lo que deja la sincronización de crónicas cuando una nombra a un jugador lesionado.
            var mention = MatchInjuryMention.Create(played.Id, MatchSide.Home, $"Portero {name}", 1, 60, "Se retiró lesionado", "se retiró lesionado",
                "pruebas", "https://crónicas.test/partido", now);
            var proposal = InjuryProposal.Create(squad.Id, unlinked.Id, mention, now);

            // El vídeo del partido jugado, ya listo para verse.
            var video = MatchVideo.Upload(squad.Id, team.Id, played.Id, season.Id, coach.Id, VideoPart.Full, $"Partido de {name}", "partido.mp4", "video/mp4",
                50_000_000, $"pruebas/{key}.mp4", now.AddDays(-2));
            video.StartProcessing(now.AddDays(-2));
            video.KeepOriginal(5_400, 720, now.AddDays(-2));
            // Y la segunda parte, comprimiéndose.
            var processing = MatchVideo.Upload(squad.Id, team.Id, played.Id, season.Id, coach.Id, VideoPart.SecondHalf, $"Segunda parte de {name}", "segunda.mp4",
                "video/mp4", 50_000_000, $"pruebas/{key}-2.mp4", now.AddHours(-1));
            processing.StartProcessing(now.AddMinutes(-30));

            var referee = Referee.Create($"Árbitro de {name}", null, now);
            var official = MatchOfficial.Assign(played.Id, referee.Id, OfficialRole.Referee, "pruebas", now);

            db.AddRange(team, second, rival, club, coach, player, squad, entry, played, upcoming, secondMatch, mention, proposal, video, processing, referee, official);
            return new Side(name, club.Id, team.Id, rival.Id, squad.Id, coach.Id, player.Id, linked.Id, unlinked.Id, played.Id, upcoming.Id, entry.Id,
                proposal.Id, second.Id, video.Id, processing.Id, referee.Id);
        }

        var a = await SideAsync("A", 1);
        var b = await SideAsync("B", 3);

        var teamC = Team.Create(ClubNames["C"], "CLC", null);
        var clubC = Club.Register(await UserAsync("club-c@aislamiento.test"), ClubNames["C"], now);
        clubC.Verify(now);
        clubC.AddTeam(teamC.Id, now);
        var coachC = Coach.Register(await UserAsync("tecnico-c@aislamiento.test"), "Técnico C", now);
        coachC.Verify(now);
        var squadC = Squad.Create(teamC.Id, season.Id, coachC.Id, now);
        var derby = Match.Schedule(season.Id, 6, b.TeamId, teamC.Id, now.AddDays(8), "Campo de las pruebas", null);
        var freeCoach = Coach.Register(await UserAsync("tecnico-libre@aislamiento.test"), "Técnico libre", now);
        freeCoach.Verify(now);
        db.AddRange(teamC, clubC, coachC, squadC, derby, freeCoach);
        await db.SaveChangesAsync();
        // Lo sembrado no pasa por los casos de uso que vacían la caché de los datos públicos (el catálogo de clubes, la liga).
        scope.ServiceProvider.GetRequiredService<PublicDataCache>().Invalidate();

        var world = new World(a, b, season.Id, competition.Id, derby.Id);
        using var client = host.CreateClient();
        foreach (var (actor, email) in Accounts)
            world.Tokens[actor] = await LoginAsync(client, email);
        return world;
    }

    internal static readonly Dictionary<string, string> ClubNames = new()
    {
        ["A"] = "CD Alameda",
        ["B"] = "CD Bosque",
        ["C"] = "CD Castañar",
    };

    private static readonly (Actor Actor, string Email)[] Accounts =
    [
        (Actor.ClubA, "club-a@aislamiento.test"),
        (Actor.CoachA, "tecnico-a@aislamiento.test"),
        (Actor.PlayerA, "jugador-a@aislamiento.test"),
        (Actor.ClubB, "club-b@aislamiento.test"),
        (Actor.CoachB, "tecnico-b@aislamiento.test"),
        (Actor.PlayerB, "jugador-b@aislamiento.test"),
        (Actor.ClubC, "club-c@aislamiento.test"),
        (Actor.CoachC, "tecnico-c@aislamiento.test"),
        (Actor.FreeCoach, "tecnico-libre@aislamiento.test"),
    ];

    private static async Task<string> LoginAsync(HttpClient client, string email)
    {
        using var response = await client.PostAsJsonAsync(new Uri("/api/auth/login", UriKind.Relative), new { email, password = Password, rememberMe = false });
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"No entra {email}: {(int)response.StatusCode} {body}");
        return JsonDocument.Parse(body).RootElement.GetProperty("accessToken").GetString()!;
    }
}
