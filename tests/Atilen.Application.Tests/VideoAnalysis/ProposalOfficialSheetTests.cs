using Atilen.Application.Squads;
using Atilen.Application.Squads.MatchSheet;
using Atilen.Domain.OfficialSheets;
using static Atilen.Application.Tests.VideoAnalysis.AnalysisProposalFixture;

namespace Atilen.Application.Tests.VideoAnalysis;

// La propuesta frente al acta de la federación: minutos, dorsales y el acta cerrada para precargar la interna.
public class ProposalOfficialSheetTests
{
    [Fact]
    public async Task With_the_closed_official_sheet_minutes_come_from_it_also_for_who_the_video_did_not_see()
    {
        var f = new AnalysisProposalFixture();
        f.Sheet = ClosedSheet(f, closed: true);
        f.Analyzed();
        Assert.True((await f.Get(f.StaffUser).Handle(new(f.Squad.Id, f.Played.Id), default)).OfficialSheetClosed);

        var result = await f.Apply(f.StaffUser).Handle(f.Everything(), default);

        // Pelayo: sus acciones son las del vídeo, pero los minutos (salió en el 70), la titularidad, el gol y la amarilla
        // son los del acta, aunque el vídeo solo lo viera 20 minutos.
        var pelayo = f.Performances.Single(p => p.SquadPlayerId == f.Pelayo.Id);
        Assert.Equal((70, true, 1, 1), (pelayo.MinutesPlayed, pelayo.Started, pelayo.Goals, pelayo.YellowCards));
        Assert.Equal((4, 2, 31), (pelayo.Shots, pelayo.ShotsOnTarget, pelayo.PassesAttempted));
        // Nel no salió en el vídeo, pero jugó el partido entero: su línea sale del acta.
        var nel = f.Performances.Single(p => p.SquadPlayerId != f.Pelayo.Id);
        Assert.Equal((90, true, 0), (nel.MinutesPlayed, nel.Started, nel.Shots));
        Assert.Equal((2, 0, 1), (result.LinesWritten, result.PlayersWithoutChanges, result.LinesFromOfficialSheet));

        // En la nota, los goles encajados son los de mientras estaba en el campo (el del rival, en el 80: Pelayo ya se había
        // ido) y las acciones del vídeo no cuentan hasta que el cuerpo técnico guarda el acta.
        Assert.Equal((true, 0), (pelayo.ActionsFromVideo, pelayo.GoalsConcededOnPitch));
        Assert.Equal((false, 1), (nel.ActionsFromVideo, nel.GoalsConcededOnPitch));
        Assert.True(result.Sheet.Entries.Single(e => e.Player.Id == f.Pelayo.Id).Performance!.ActionsFromVideo);
        var withoutActions = pelayo.Rating;

        await f.Record(f.StaffUser).Handle(new RecordMatchSheetCommand(f.Squad.Id, f.Played.Id, [MatchSheetEntryInput.From(pelayo), MatchSheetEntryInput.From(nel)]), default);

        Assert.False(pelayo.ActionsFromVideo);
        Assert.True(pelayo.Rating > withoutActions);
        Assert.Equal(0, pelayo.GoalsConcededOnPitch);
    }

    [Fact]
    public async Task A_provisional_sheet_or_unticking_it_leaves_the_minutes_to_the_video()
    {
        foreach (var (closed, fill) in new[] { (false, true), (true, false) })
        {
            var f = new AnalysisProposalFixture();
            f.Sheet = ClosedSheet(f, closed);
            f.Analyzed();

            var result = await f.Apply(f.StaffUser).Handle(f.Everything() with { FillFromOfficialSheet = fill }, default);

            var line = Assert.Single(f.Performances);
            Assert.Equal((20, false, 1), (line.MinutesPlayed, line.Started, line.Goals));
            Assert.Equal(0, result.LinesFromOfficialSheet);
        }
    }

    [Fact]
    public async Task The_shirt_number_in_the_internal_sheet_is_always_the_one_in_the_official_sheet()
    {
        var f = new AnalysisProposalFixture();
        var nel = f.Squad.ActivePlayers.Single(p => p.Id != f.Pelayo.Id);
        RecordMatchSheetCommand Both() => new(f.Squad.Id, f.Played.Id, [PlayedLine(f.Pelayo.Id), PlayedLine(nel.Id)]);

        // Sin acta oficial no hay dorsal: no se escribe a mano.
        var before = await f.Record(f.StaffUser).Handle(Both(), default);
        Assert.All(f.Performances, p => Assert.Null(p.ShirtNumber));
        Assert.False(before.OfficialSheet);
        Assert.All(before.Entries, e => Assert.Null(e.OfficialShirtNumber));

        // Con ella, el de cada uno en el acta aunque su ficha diga otro: Pelayo (el 9 en la ficha) jugó con el 14.
        f.Sheet = OfficialMatchSheet.Create(f.Played.Id, "test", "1", null, Now);
        f.Sheet.Apply(new OfficialSheetData(null, "CD Vallobín", "Real Titánico", 2, 1,
        [
            new(MatchSide.Home, 14, "FERNANDEZ, PELAYO", true, 0, 70, 70, 1, 0, 0, 0, false),
            new(MatchSide.Home, 13, "SUAREZ, NEL", true, 0, null, 90, 0, 0, 0, 0, false),
            new(MatchSide.Away, 9, "GARCIA, JUAN", true, 0, null, 90, 1, 0, 0, 0, false),
        ], [new(MatchSide.Away, OfficialEventType.Goal, 80, null, "GARCIA, JUAN", null)]), Now, true);

        var after = await f.Record(f.StaffUser).Handle(Both(), default);

        Assert.Equal((14, 13), (f.Performances.Single(p => p.SquadPlayerId == f.Pelayo.Id).ShirtNumber, f.Performances.Single(p => p.SquadPlayerId == nel.Id).ShirtNumber));
        Assert.True(after.OfficialSheet);
        var pelayo = after.Entries.Single(e => e.Player.Id == f.Pelayo.Id);
        Assert.Equal((14, 14), (pelayo.OfficialShirtNumber, pelayo.Performance!.MatchShirtNumber));
    }

    [Fact]
    public async Task Whoever_writes_the_sheet_gets_the_closed_official_sheet_to_preload_it()
    {
        var f = new AnalysisProposalFixture();
        var nel = f.Squad.ActivePlayers.Single(p => p.Id != f.Pelayo.Id);

        // Sin acta oficial no hay nada que precargar.
        var empty = await f.GetSheet(f.StaffUser).Handle(new GetMatchSheetQuery(f.Squad.Id, f.Played.Id), default);
        Assert.All(empty.Entries, e => Assert.Null(e.Official));
        Assert.Null(empty.OfficialUnmatched);
        Assert.False(empty.Match.OfficialSheetProvisional);

        // Pelayo vio dos amarillas (la roja va con ellas) y marcó de penalti; Manu entró en el 88 y no tiene ficha; el
        // suplente que no salió no tiene línea y lo del rival no es nuestro.
        f.Sheet = OfficialMatchSheet.Create(f.Played.Id, "test", "1", null, Now);
        f.Sheet.Apply(new OfficialSheetData(null, "CD Vallobín", "Real Titánico", 2, 1,
        [
            new(MatchSide.Home, 9, "FERNANDEZ, PELAYO", true, 0, 70, 70, 0, 1, 0, 2, false),
            new(MatchSide.Home, 1, "SUAREZ, NEL", true, 0, null, 90, 0, 0, 0, 0, false),
            new(MatchSide.Home, 15, "GONZALEZ, MANU", false, 88, null, 0, 1, 0, 0, 0, false),
            new(MatchSide.Home, 12, "LOPEZ, XUAN", false, null, null, 0, 0, 0, 0, 0, false),
            new(MatchSide.Away, 9, "GARCIA, JUAN", true, 0, null, 90, 1, 0, 0, 0, false),
        ], [new(MatchSide.Away, OfficialEventType.Goal, 80, null, "GARCIA, JUAN", null)]), Now, true);

        var sheet = await f.GetSheet(f.StaffUser).Handle(new GetMatchSheetQuery(f.Squad.Id, f.Played.Id), default);

        Assert.Equal(new MatchSheetOfficialLineDto(true, 70, 1, 2, true), sheet.Entries.Single(e => e.Player.Id == f.Pelayo.Id).Official);
        Assert.Equal(new MatchSheetOfficialLineDto(true, 90, 0, 0, false), sheet.Entries.Single(e => e.Player.Id == nel.Id).Official);
        var manu = Assert.Single(sheet.OfficialUnmatched!);
        Assert.Equal(new OfficialUnmatchedPlayerDto("GONZALEZ, MANU", 15, false, 1, 1), manu);
        Assert.False(sheet.Match.OfficialSheetProvisional);

        // El club la lee, pero no la escribe: no se le da para precargar.
        var club = await f.GetSheet(f.ClubUser).Handle(new GetMatchSheetQuery(f.Squad.Id, f.Played.Id), default);
        Assert.All(club.Entries, e => Assert.Null(e.Official));
        Assert.Null(club.OfficialUnmatched);

        // Un acta sin cerrar no vale: le pueden faltar los cambios, los goles y las tarjetas. La página dice que el árbitro
        // aún no la ha cerrado, a quien la escribe y a quien la lee.
        f.Sheet = ClosedSheet(f, closed: false);
        var provisional = await f.GetSheet(f.StaffUser).Handle(new GetMatchSheetQuery(f.Squad.Id, f.Played.Id), default);
        Assert.All(provisional.Entries, e => Assert.Null(e.Official));
        Assert.Null(provisional.OfficialUnmatched);
        Assert.True(provisional.Match.OfficialSheetProvisional);
        Assert.True((await f.GetSheet(f.ClubUser).Handle(new GetMatchSheetQuery(f.Squad.Id, f.Played.Id), default)).Match.OfficialSheetProvisional);
    }

    private static OfficialMatchSheet ClosedSheet(AnalysisProposalFixture f, bool closed)
    {
        var sheet = OfficialMatchSheet.Create(f.Played.Id, "test", "1", null, Now);
        sheet.Apply(new OfficialSheetData(null, "CD Vallobín", "Real Titánico", 2, 1,
        [
            new(MatchSide.Home, 9, "FERNANDEZ, PELAYO", true, 0, 70, 70, 1, 0, 0, 1, false),
            new(MatchSide.Home, 1, "SUAREZ, NEL", true, 0, null, 90, 0, 0, 0, 0, false),
            new(MatchSide.Away, 9, "GARCIA, JUAN", true, 0, null, 90, 1, 0, 0, 0, false),
        ], [new(MatchSide.Away, OfficialEventType.Goal, 80, null, "GARCIA, JUAN", null)]), Now, closed);
        return sheet;
    }
}
