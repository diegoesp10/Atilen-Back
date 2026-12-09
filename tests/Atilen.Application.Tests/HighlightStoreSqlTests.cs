using Microsoft.EntityFrameworkCore;
using Atilen.Domain.Coaches;
using Atilen.Domain.Highlights;
using Atilen.Domain.Players;
using Atilen.Domain.Videos;
using Atilen.Infrastructure.Persistence;
using Atilen.Infrastructure.Persistence.Stores;

namespace Atilen.Application.Tests;

// Cuántas jugadas tiene cada cuenta y cuántas le cubre el club, contra SQL Server de verdad: sin club (el cuerpo técnico en
// su Agenda, o un jugador sin club) la consulta acababa en COUNT(NULL) y la pestaña «Jugadas» daba un 500 (06-12-2026).
public class HighlightStoreSqlTests
{
    [LocalSqlFact]
    public async Task Counts_the_library_of_each_account_with_or_without_a_club_that_covers_it()
    {
        // Base creada solo para esta prueba; nunca usa ni borra la base de desarrollo.
        var database = $"Atilen_HighlightCount_{Guid.NewGuid():N}";
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(
            $"Server=localhost;Database={database};Integrated Security=True;TrustServerCertificate=True;Connect Timeout=10").Options;
        await using var db = new AppDbContext(options);
        try
        {
            await db.Database.MigrateAsync();
            var now = DateTimeOffset.UtcNow;
            var club = Guid.NewGuid();
            var coach = Coach.Register(Guid.NewGuid(), "Abel Pablo", now);
            var player = Player.Register(Guid.NewGuid(), "Pelayo Fernández", Position.Forward, null, now);
            db.AddRange(coach, player);
            await db.SaveChangesAsync();
            var store = new HighlightStore(db);
            var accounts = new[] { coach.UserId, player.UserId };

            // Biblioteca vacía: cero, haya club o no.
            foreach (var cover in new Guid?[] { null, club })
            {
                var empty = await store.CountAsync(accounts, cover);
                Assert.Equal(new HighlightCount(0, 0), empty[coach.UserId]);
                Assert.Equal(new HighlightCount(0, 0), empty[player.UserId]);
            }

            var video = MatchVideo.Upload(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), coach.Id, VideoPart.Full,
                "CD Vallobín vs Real Titánico 04-12-2026", "partido.mp4", "video/mp4", 2_700_000_000, "clubs/cd-vallobin/partido.mp4", now);
            video.StartProcessing(now);
            video.KeepOriginal(5400, 1080, now);
            var clips = new[] { HighlightClip.Cut(video, 100, 110, now), HighlightClip.Cut(video, 200, 210, now) };
            Highlight Save(HighlightClip clip, HighlightOwner owner, Guid? coveredBy) =>
                Highlight.Save(clip.Id, owner, "Jugada", HighlightKind.Goal, HighlightOrigin.Manual, [], coveredBy, now);
            db.AddRange(clips);
            db.AddRange(
                Save(clips[0], HighlightOwner.Coach(coach.UserId, coach.Id), club),
                Save(clips[0], HighlightOwner.Player(player.UserId, player.Id), club),
                Save(clips[1], HighlightOwner.Player(player.UserId, player.Id), null));
            await db.SaveChangesAsync();

            var withoutClub = await store.CountAsync(accounts, null);
            var withClub = await store.CountAsync(accounts, club);
            var otherClub = await store.CountAsync(accounts, Guid.NewGuid());

            Assert.Equal((new HighlightCount(1, 0), new HighlightCount(2, 0)), (withoutClub[coach.UserId], withoutClub[player.UserId]));
            Assert.Equal((new HighlightCount(1, 1), new HighlightCount(2, 1)), (withClub[coach.UserId], withClub[player.UserId]));
            Assert.Equal((new HighlightCount(1, 0), new HighlightCount(2, 0)), (otherClub[coach.UserId], otherClub[player.UserId]));

            // Lo que cubre cada club, de sus jugadores y de su cuerpo técnico («Mi suscripción»): la del jugador que paga su
            // licencia no cuenta.
            Assert.Equal(new HighlightClubCover(Players: 1, Staff: 1), await store.CountCoveredByClubAsync(club));
            Assert.Equal(new HighlightClubCover(0, 0), await store.CountCoveredByClubAsync(Guid.NewGuid()));
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }
}
