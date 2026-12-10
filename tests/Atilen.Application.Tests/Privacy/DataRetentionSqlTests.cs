using Atilen.Application.Abstractions.Videos;
using Atilen.Application.Privacy.Retention;
using Atilen.Domain.Attendance;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Competitions;
using Atilen.Domain.Licensing;
using Atilen.Domain.Matches;
using Atilen.Domain.MatchReports;
using Atilen.Domain.OfficialSheets;
using Atilen.Domain.Passes;
using Atilen.Domain.Performances;
using Atilen.Domain.Players;
using Atilen.Domain.Privacy;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using Atilen.Domain.Trainings;
using Atilen.Domain.Videos;
using Atilen.Infrastructure.Identity;
using Atilen.Infrastructure.Persistence;
using Atilen.Infrastructure.Persistence.Stores;
using Atilen.Infrastructure.Privacy;
using Microsoft.EntityFrameworkCore;

namespace Atilen.Application.Tests.Privacy;

// La purga de los plazos sobre la base de verdad: las claves ajenas sin cascada solo fallan en SQL Server. Cada prueba crea
// su propia base y la borra al terminar; nunca usa la de desarrollo.
public class DataRetentionSqlTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static readonly DateTimeOffset ClosedClubCutoff = Now - RetentionPeriods.ClosedClub;
    private static readonly DateTimeOffset PaymentsCutoff = Now - RetentionPeriods.Payments;

    [LocalSqlFact]
    public async Task A_squad_closed_for_a_year_goes_with_everything_but_the_money()
    {
        await WithDatabaseAsync(async options =>
        {
            Seeded closed, recent;
            await using (var db = new AppDbContext(options))
            {
                closed = await SeedClubAsync(db, "Cerrado", closedAt: Now.AddDays(-400));
                recent = await SeedClubAsync(db, "Reciente", closedAt: Now.AddDays(-10));
                // Una lesión de otra temporada que es recaída de una de la plantilla cerrada: se queda, sin el enlace.
                await db.PlayerInjuries.Where(i => i.Id == recent.InjuryId)
                    .ExecuteUpdateAsync(set => set.SetProperty(i => i.RelapseOfInjuryId, closed.InjuryId));
            }

            // Mientras le queden vídeos, la plantilla espera: sus archivos solo los borra el servicio de vídeo.
            await using (var db = new AppDbContext(options))
            {
                Assert.Empty(await new SquadStore(db).GetIdsClosedBeforeAsync(ClosedClubCutoff, 10));
                Assert.Null(await new ClosedSquadEraser(db).EraseAsync(closed.SquadId, ClosedClubCutoff, default));
            }

            var removed = new List<string>();
            await using (var db = new AppDbContext(options))
            {
                Assert.Equal(2, await VideoServiceStep(db, removed).Handle(new DeleteClosedSquadVideosCommand(10), default));
                Assert.Equal(0, await VideoServiceStep(db, removed).Handle(new DeleteClosedSquadVideosCommand(10), default));
                Assert.Equal([$"video:{closed.VideoKey}", $"subida:{closed.UploadKey}"], removed);
            }

            await using (var db = new AppDbContext(options))
            {
                Assert.Equal([closed.SquadId], await new SquadStore(db).GetIdsClosedBeforeAsync(ClosedClubCutoff, 10));
                var eraser = new ClosedSquadEraser(db);
                Assert.Null(await eraser.EraseAsync(recent.SquadId, ClosedClubCutoff, default));
                Assert.Null(await eraser.EraseAsync(Guid.NewGuid(), ClosedClubCutoff, default));

                var files = await eraser.EraseAsync(closed.SquadId, ClosedClubCutoff, default);
                Assert.NotNull(files);
                Assert.Equal([closed.DocumentKey], files.InjuryDocuments);
            }

            await using (var db = new AppDbContext(options))
            {
                var squad = closed.SquadId;
                Assert.False(await db.Squads.AnyAsync(s => s.Id == squad));
                Assert.False(await db.SquadPlayers.AnyAsync(p => p.SquadId == squad));
                Assert.False(await db.SquadStaff.AnyAsync(s => s.SquadId == squad));
                Assert.False(await db.PlayerInjuries.AnyAsync(i => i.SquadId == squad));
                Assert.False(await db.InjuryDocuments.AnyAsync(d => d.SquadId == squad));
                Assert.False(await db.Set<InjuryProposal>().AnyAsync(p => p.SquadId == squad));
                Assert.False(await db.Performances.AnyAsync(p => p.SquadId == squad));
                Assert.False(await db.TrainingSessions.AnyAsync(s => s.SquadId == squad));
                // Solo queda la asistencia del otro club: sus dos jugadores y el de prueba.
                Assert.Equal(3, await db.Set<TrainingAttendance>().CountAsync());
                Assert.False(await db.MatchCallUps.AnyAsync(c => c.SquadId == squad));
                Assert.False(await db.TrialPlayers.AnyAsync(t => t.SquadId == squad));
                Assert.False(await db.Exercises.AnyAsync(e => e.SquadId == squad));
                Assert.False(await db.MatchVideos.AnyAsync(v => v.SquadId == squad));
                Assert.False(await db.VideoUploads.AnyAsync(u => u.SquadId == squad));
                Assert.False(await db.MatchPasses.AnyAsync(p => p.SquadId == squad));

                // Las compras y el saldo siguen su propio plazo; la plantilla del club que se cerró hace poco, entera (con su vídeo).
                Assert.True(await db.PassSales.AnyAsync(s => s.ClubId == closed.ClubId));
                Assert.True(await db.PassTransactions.AnyAsync(t => t.ClubId == closed.ClubId));
                Assert.True(await db.Squads.AnyAsync(s => s.Id == recent.SquadId));
                Assert.True(await db.MatchVideos.AnyAsync(v => v.Id == recent.VideoId && v.DeletedAt == null));
                Assert.Null((await db.PlayerInjuries.SingleAsync(i => i.Id == recent.InjuryId)).RelapseOfInjuryId);
            }

            // Después, lo del club que no cuelga de la plantilla: taquilla, partidos propios y nombramientos sin usar.
            await using (var db = new AppDbContext(options))
            {
                Assert.Equal(5, await new ExpiredDataEraser(db).EraseClosedClubsAsync(ClosedClubCutoff, default));
                Assert.False(await db.Set<MatchAttendance>().AnyAsync(a => a.ClubId == closed.ClubId));
                Assert.False(await db.Set<OwnMatch>().AnyAsync(m => m.ClubId == closed.ClubId));
                Assert.False(await db.CoachAppointments.AnyAsync(a => a.ClubId == closed.ClubId));
                Assert.Equal(2, await db.CoachAppointments.CountAsync(a => a.ClubId == recent.ClubId));
                Assert.Equal(2, await db.Set<MatchAttendance>().CountAsync(a => a.ClubId == recent.ClubId));
            }
        });
    }

    [LocalSqlFact]
    public async Task Purchases_and_payments_of_gone_accounts_are_erased_after_six_years()
    {
        await WithDatabaseAsync(async options =>
        {
            var longAgo = Now.AddYears(-7);
            var buyerGone = Guid.NewGuid();
            var buyerHere = Guid.NewGuid();
            Seeded old, active, young;
            Guid oldLicense, youngLicense, goneCoachLicense, recentCoachLicense;
            Guid oldSaleOfGone, recentSaleOfGone, oldSaleOfHere, oldPass;
            await using (var db = new AppDbContext(options))
            {
                db.Users.Add(new ApplicationUser { Id = buyerHere, UserName = "sigue@pruebas.test", Email = "sigue@pruebas.test" });
                old = await SeedClubAsync(db, "Antiguo", closedAt: longAgo);
                young = await SeedClubAsync(db, "Joven", closedAt: Now.AddYears(-2));
                active = await SeedClubAsync(db, "Activo", closedAt: null);

                // Un club cerrado hace 7 años: su cuenta de cobro, un cobro y su licencia.
                var account = ClubPayoutAccount.Open(old.ClubId, "fake", "acct_antiguo", longAgo);
                account.Update(PayoutAccountStatus.Active, "1234", longAgo);
                var payout = ClubPayout.Request(account, 600, "EUR", null, "CD Antiguo", false, longAgo);
                var license = AccountLicense.StartForClub(old.ClubId, DateOnly.FromDateTime(longAgo.UtcDateTime), 30, longAgo);
                var youngClubLicense = AccountLicense.StartForClub(young.ClubId, DateOnly.FromDateTime(longAgo.UtcDateTime), 30, longAgo);
                (oldLicense, youngLicense) = (license.Id, youngClubLicense.Id);
                db.AddRange(account, payout, PassTransaction.ForPayout(payout, "CD Antiguo", "Cobro"), license, youngClubLicense);

                // Técnicos borrados hace 7 años y hace uno, con su licencia.
                var goneCoach = Coach.Register(Guid.NewGuid(), "Se fue hace mucho", longAgo);
                goneCoach.Forget(longAgo);
                var recentCoach = Coach.Register(Guid.NewGuid(), "Se fue hace poco", longAgo);
                recentCoach.Forget(Now.AddYears(-1));
                var goneLicense = AccountLicense.StartForCoach(goneCoach.Id, DateOnly.FromDateTime(longAgo.UtcDateTime), 30, longAgo);
                var recentLicense = AccountLicense.StartForCoach(recentCoach.Id, DateOnly.FromDateTime(longAgo.UtcDateTime), 30, longAgo);
                (goneCoachLicense, recentCoachLicense) = (goneLicense.Id, recentLicense.Id);
                db.AddRange(goneCoach, recentCoach, goneLicense, recentLicense);

                // En el club activo: compras de una cuenta borrada (hace 7 años y hace uno) y de una que sigue (hace 7 años).
                var (pass, sale) = Sale(active, buyerGone, "Comprador borrado", longAgo);
                var (_, recentSale) = Sale(active, buyerGone, "Comprador borrado", Now.AddYears(-1));
                var (_, hereSale) = Sale(active, buyerHere, "Comprador que sigue", longAgo);
                db.Add(pass);
                db.AddRange(sale, recentSale, hereSale);
                db.AddRange(
                    PassTransaction.ForSale(sale, pass, "CD Activo", "Pase", "Comprador borrado"),
                    PassTransaction.ForSale(recentSale, pass, "CD Activo", "Pase", "Comprador borrado"),
                    PassTransaction.ForSale(hereSale, pass, "CD Activo", "Pase", "Comprador que sigue"));
                (oldSaleOfGone, recentSaleOfGone, oldSaleOfHere, oldPass) = (sale.Id, recentSale.Id, hereSale.Id, pass.Id);
                await db.SaveChangesAsync();
            }

            await using (var db = new AppDbContext(options))
            {
                Assert.True(await new ExpiredDataEraser(db).ErasePaymentsAsync(PaymentsCutoff, default) > 0);
            }

            await using (var db = new AppDbContext(options))
            {
                // El club cerrado hace 7 años: sin rastro de su saldo ni de su licencia. El de hace 2, intacto.
                Assert.False(await db.PassSales.AnyAsync(s => s.ClubId == old.ClubId));
                Assert.False(await db.PassTransactions.AnyAsync(t => t.ClubId == old.ClubId));
                Assert.False(await db.ClubPayouts.AnyAsync(p => p.ClubId == old.ClubId));
                Assert.False(await db.ClubPayoutAccounts.AnyAsync(a => a.ClubId == old.ClubId));
                Assert.False(await db.AccountLicenses.AnyAsync(l => l.Id == oldLicense));
                Assert.True(await db.PassSales.AnyAsync(s => s.ClubId == young.ClubId));
                Assert.True(await db.AccountLicenses.AnyAsync(l => l.Id == youngLicense));

                Assert.False(await db.AccountLicenses.AnyAsync(l => l.Id == goneCoachLicense));
                Assert.True(await db.AccountLicenses.AnyAsync(l => l.Id == recentCoachLicense));

                // En el club activo, la compra antigua de la cuenta borrada se va; su movimiento y su pase quedan sin el nombre.
                Assert.False(await db.PassSales.AnyAsync(s => s.Id == oldSaleOfGone));
                Assert.True(await db.PassSales.AnyAsync(s => s.Id == recentSaleOfGone));
                Assert.True(await db.PassSales.AnyAsync(s => s.Id == oldSaleOfHere));
                var movement = await db.PassTransactions.SingleAsync(t => t.PassSaleId == oldSaleOfGone);
                Assert.Equal(((Guid?)null, AccountDeletion.ErasedAccountName), (movement.ActorUserId, movement.ActorName));
                Assert.Equal("Comprador borrado", (await db.PassTransactions.SingleAsync(t => t.PassSaleId == recentSaleOfGone)).ActorName);
                Assert.Equal("Comprador que sigue", (await db.PassTransactions.SingleAsync(t => t.PassSaleId == oldSaleOfHere)).ActorName);
                var pass = await db.MatchPasses.SingleAsync(p => p.Id == oldPass);
                Assert.Equal((true, AccountDeletion.ErasedAccountName), (pass.IsRedeemed, pass.RedeemedByName));
            }

            // Una segunda pasada no encuentra nada más.
            await using (var db = new AppDbContext(options))
            {
                Assert.Equal(0, await new ExpiredDataEraser(db).ErasePaymentsAsync(PaymentsCutoff, default));
            }
        });
    }

    [LocalSqlFact]
    public async Task Deletion_proofs_and_cookie_choices_go_when_their_deadline_passes()
    {
        await WithDatabaseAsync(async options =>
        {
            var longAgo = Now.AddYears(-6);
            AccountDeletion completedLongAgo, cancelledLongAgo, completedLately, pending;
            CookieConsent oldChoice, recentChoice;
            await using (var db = new AppDbContext(options))
            {
                completedLongAgo = AccountDeletion.Request(Guid.NewGuid(), null, Guid.NewGuid(), null, longAgo);
                completedLongAgo.Complete(longAgo.AddDays(30));
                cancelledLongAgo = AccountDeletion.Request(Guid.NewGuid(), null, Guid.NewGuid(), null, longAgo);
                cancelledLongAgo.Cancel(longAgo.AddDays(2));
                completedLately = AccountDeletion.Request(Guid.NewGuid(), null, Guid.NewGuid(), null, Now.AddYears(-1));
                completedLately.Complete(Now.AddYears(-1).AddDays(30));
                pending = AccountDeletion.Request(Guid.NewGuid(), null, Guid.NewGuid(), null, Now.AddDays(-3));
                oldChoice = CookieConsent.Record(Guid.NewGuid().ToString(), null, true, ConsentAction.AcceptAll, "1", Now.AddYears(-3));
                recentChoice = CookieConsent.Record(Guid.NewGuid().ToString(), null, false, ConsentAction.RejectAll, "1", Now.AddMonths(-13));
                db.AddRange(completedLongAgo, cancelledLongAgo, completedLately, pending, oldChoice, recentChoice);
                await db.SaveChangesAsync();
            }

            await using (var db = new AppDbContext(options))
            {
                Assert.Equal(2, await new AccountDeletionStore(db).PurgeSettledBeforeAsync(Now - RetentionPeriods.DeletionProof));
                Assert.Equal(1, await new CookieStore(db).PurgeConsentsBeforeAsync(Now - RetentionPeriods.CookieConsents));
                Assert.Equal(new[] { completedLately.Id, pending.Id }.Order(), (await db.AccountDeletions.Select(d => d.Id).ToListAsync()).Order());
                Assert.Equal([recentChoice.Id], await db.CookieConsents.Select(c => c.Id).ToListAsync());
            }
        });
    }

    // ------------------------------------------------------------ apoyo

    private sealed record Seeded(
        Guid ClubId, Guid TeamId, Guid SquadId, Guid MatchId, Guid InjuryId, Guid VideoId, string VideoKey, string UploadKey, string DocumentKey);

    // Un club con su equipo y su plantilla llena: técnico nombrado, jugador con una lesión y su documento, una posible lesión
    // de las crónicas, un entrenamiento con un ejercicio de la plantilla y la asistencia (también de un jugador a prueba), la
    // convocatoria del próximo partido, la nota del último, su vídeo y una subida a medias, un pase vendido, la taquilla de
    // un partido de liga y de un amistoso, y un nombramiento sin usar. closedAt: cuándo se dio de baja el club (null, sigue).
    private static async Task<Seeded> SeedClubAsync(AppDbContext db, string name, DateTimeOffset? closedAt)
    {
        var key = name.ToLowerInvariant();
        var today = Squad.Today(Now);
        var competition = Competition.Create($"Liga {name}", "Primera", CompetitionLevel.Regional, 1, null, "Asturias", null);
        var year = SeasonYear.Create($"Temporada {name}", today.AddMonths(-3), today.AddMonths(6));
        var season = competition.AddSeason($"Temporada {name}", year.StartsOn, year.EndsOn, null, year.Id);
        var team = Team.Create($"CD {name}", name[..3].ToUpperInvariant(), null);
        var rival = Team.Create($"Rival {name}", $"R{name[..2].ToUpperInvariant()}", null);
        var club = Club.Register(Guid.NewGuid(), $"CD {name}", Now);
        club.AddTeam(team.Id, Now);
        var head = Coach.Register(Guid.NewGuid(), $"Primer entrenador {name}", Now);
        var assistant = Coach.Register(Guid.NewGuid(), $"Segundo {name}", Now);
        var player = Player.Register(Guid.NewGuid(), $"Jugador {name}", Position.Forward, null, Now);
        var editor = SquadEditor.Coach(head.Id);

        var appointment = CoachAppointment.Create(club.Id, team.Id, season.Id, $"Segundo {name}", $"segundo-{key}@pruebas.test",
            StaffRole.AssistantCoach, today, today.AddMonths(6), Now);
        var unused = CoachAppointment.Create(club.Id, team.Id, season.Id, $"Delegado {name}", null, StaffRole.Delegate, today, today.AddMonths(6), Now);
        var squad = Squad.Create(team.Id, season.Id, head.Id, Now);
        squad.AddStaff(assistant.Id, StaffRole.AssistantCoach, Now, appointmentId: appointment.Id);
        var entry = squad.LinkPlayer(squad.AddPlayer($"Jugador {name}", Position.Forward, 9, null, Now).Id, player.Id);
        var keeper = squad.AddPlayer($"Portero {name}", Position.Goalkeeper, 1, null, Now);

        var played = Match.Schedule(season.Id, 1, team.Id, rival.Id, Now.AddDays(-3), "Campo", null);
        played.RecordResult(2, 1, Now.AddDays(-3).AddHours(2));
        var upcoming = Match.Schedule(season.Id, 2, rival.Id, team.Id, Now.AddDays(4), "Campo del rival", null);

        var type = InjuryTypeDefinition.Create($"purga-{key}", $"Lesión de la purga {name}", 7, 0, Now);
        var injury = PlayerInjury.Create(squad, entry, editor, type, "Golpe", today.AddDays(-3), null, Now);
        var documentKey = $"lesiones/{key}.pdf";
        var document = InjuryDocument.Create(injury, editor, InjuryDocumentKind.MedicalReport, "parte.pdf", "application/pdf", 2_000, documentKey, null, Now);
        var mention = MatchInjuryMention.Create(played.Id, MatchSide.Home, $"Portero {name}", 1, 60, "Se retiró lesionado", "se retiró lesionado",
            "pruebas", $"https://crónicas.test/{key}", Now);
        var proposal = InjuryProposal.Create(squad.Id, keeper.Id, mention, Now);

        var exercise = Exercise.Create(squad, editor, "Rondo", ExerciseType.Technical, 15, null, null, Now);
        var trial = TrialPlayer.Create(squad, editor, $"A prueba {name}", null, Now);
        var session = TrainingSession.Plan(squad, editor, TrainingKind.Season, null, Now.AddDays(-2), 90, null, null, Now);
        // Los bloques se ponen antes del entrenamiento; la asistencia, después.
        session.ReplaceItems([new(exercise.Id, "Rondo", ExerciseType.Technical, 15, null)], Now.AddDays(-3));
        session.AddTrialPlayer(trial, Now.AddDays(-3));
        session.SetAttendance(entry.Id, AttendanceStatus.Attended, null, Now);
        session.SetTrialAttendance(trial.Id, AttendanceStatus.Attended, null, Now);
        var callUp = MatchCallUp.Draft(squad, upcoming, editor, Now);
        callUp.Arrange(squad, 7, new HashSet<Guid> { entry.Id }, upcoming.KickoffAt.AddHours(-1), null, "Campo", null, Now);
        var performance = PlayerMatchPerformance.Record(squad, entry, played, editor,
            new PerformanceStats(true, 90, 1, 0, 2, 1, 0, 0, 0, 0, 0, false, null), Now);

        var videoKey = $"videos/{key}.mp4";
        var video = MatchVideo.Upload(squad.Id, team.Id, played.Id, season.Id, head.Id, VideoPart.Full, "Partido", "partido.mp4", "video/mp4",
            50_000_000, videoKey, Now);
        var uploadKey = $"videos/{key}-subida.mp4";
        var upload = VideoUploadSession.Begin(squad.Id, played.Id, head.Id, VideoPart.SecondHalf, "segunda.mp4", "video/mp4", 50_000_000,
            8_000_000, uploadKey, Now, TimeSpan.FromDays(1));

        var (pass, sale) = Sale(new Seeded(club.Id, team.Id, squad.Id, played.Id, injury.Id, video.Id, videoKey, uploadKey, documentKey),
            Guid.NewGuid(), "Comprador", Now);
        var own = OwnMatch.Create(club.Id, team.Id, new OwnMatchDraft(OwnMatchKind.Friendly, "Amistoso", null, Now.AddDays(-10), null), Now);

        db.AddRange(competition, year, team, rival, club, head, assistant, player, appointment, unused, squad, played, upcoming, type, injury,
            document, mention, proposal, exercise, trial, session, callUp, performance, video, upload, pass, sale,
            PassTransaction.ForSale(sale, pass, club.Name, "Pase", "Comprador"), own,
            MatchAttendance.Create(club.Id, team.Id, played.Id, Now), MatchAttendance.ForOwnMatch(club.Id, team.Id, own.Id, Now));
        await db.SaveChangesAsync();

        if (closedAt is { } at)
        {
            club.Close(at);
            squad.Close(at);
            await db.SaveChangesAsync();
        }
        return new Seeded(club.Id, team.Id, squad.Id, played.Id, injury.Id, video.Id, videoKey, uploadKey, documentKey);
    }

    // El paso del servicio de vídeo, con el almacén de mentira: apunta lo que borra.
    private static DeleteClosedSquadVideosHandler VideoServiceStep(AppDbContext db, List<string> removed)
    {
        Task Remove(string kind, object?[]? args)
        {
            removed.Add($"{kind}:{args![0]}");
            return Task.CompletedTask;
        }

        var storage = Stub<IVideoStorage>((method, args) => method switch
        {
            nameof(IVideoStorage.DeleteAsync) => Remove("video", args),
            nameof(IVideoStorage.DiscardUploadAsync) => Remove("subida", args),
            _ => throw new NotSupportedException(method),
        });
        var processing = Stub<IVideoProcessingSignal>((method, _) => method == nameof(IVideoProcessingSignal.Cancel) ? null : throw new NotSupportedException(method));
        return new DeleteClosedSquadVideosHandler(new MatchVideoStore(db), new VideoUploadStore(db), storage, processing, db, TimeProvider.System);
    }

    // Un pase de la plantilla comprado y canjeado por buyer en paidAt (la venta no tiene clave ajena al pase: puede guardarse
    // sola).
    private static (MatchPass Pass, PassSale Sale) Sale(Seeded club, Guid buyer, string buyerName, DateTimeOffset paidAt)
    {
        var pass = MatchPass.Create(club.SquadId, club.TeamId, club.MatchId, club.ClubId, true, true, false, 500, "EUR", null, null, club.ClubId,
            paidAt, TimeSpan.FromDays(30));
        pass.Redeem(buyer, buyerName, paidAt);
        return (pass, PassSale.Record(pass, buyer, 60, "fake", $"fake_{Guid.NewGuid():N}", paidAt));
    }

    private static async Task WithDatabaseAsync(Func<DbContextOptions<AppDbContext>, Task> test)
    {
        var database = $"Atilen_Retention_{Guid.NewGuid():N}";
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(
            $"Server=localhost;Database={database};Integrated Security=True;TrustServerCertificate=True;Connect Timeout=10").Options;
        await using var setup = new AppDbContext(options);
        try
        {
            await setup.Database.MigrateAsync();
            await test(options);
        }
        finally
        {
            await setup.Database.EnsureDeletedAsync();
        }
    }
}
