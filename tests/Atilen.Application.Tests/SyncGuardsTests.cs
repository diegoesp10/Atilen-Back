using Atilen.Application.Abstractions.OfficialSheets;
using Atilen.Application.Sanctions;
using Atilen.Application.Sync;
using Atilen.Domain.Sanctions;

namespace Atilen.Application.Tests;

// Lo que delata que futbolasturiano.es o asturfutbol.es han cambiado y se están leyendo mal: entonces no se toca lo
// guardado y la ejecución termina con el error (que avisa al administrador).
public class SyncGuardsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void An_empty_answer_is_only_suspicious_when_something_was_stored()
    {
        Assert.Null(SyncGuards.NoCompetitions(0, 0));
        Assert.Null(SyncGuards.NoCompetitions(12, 12));
        Assert.Equal("la web no ha devuelto ninguna liga y había 12 guardadas; no se ha tocado nada; puede que la web haya cambiado", SyncGuards.NoCompetitions(0, 12));

        Assert.Null(SyncGuards.NoMatches(0, 0));
        Assert.Null(SyncGuards.NoMatches(9, 380));
        Assert.Equal("la web ha devuelto 0 partidos y había 380 guardados; no se ha tocado nada; puede que la web haya cambiado", SyncGuards.NoMatches(0, 380));
    }

    [Fact]
    public void A_few_matches_with_unknown_teams_are_skipped_but_most_of_them_stop_the_league()
    {
        Assert.Null(SyncGuards.UnknownTeams(0, 10));
        Assert.Null(SyncGuards.UnknownTeams(5, 10));
        Assert.Equal("6 de 10 partidos con equipos que no están en la liga; no se ha tocado nada; puede que la web haya cambiado", SyncGuards.UnknownTeams(6, 10));
    }

    [Fact]
    public void Played_matches_never_go_down_so_a_table_where_most_of_them_do_is_kept()
    {
        // Una corrección (un partido anulado) baja uno; la mayoría, no.
        Assert.Null(SyncGuards.Standings(16, [(10, 11), (10, 9), (10, 11), (10, 10)], 16));
        Assert.Null(SyncGuards.Standings(2, [(10, 0), (10, 0)], 2));
        Assert.Equal("3 de 4 equipos con menos partidos jugados que lo guardado; clasificación no se ha tocado nada; puede que la web haya cambiado",
            SyncGuards.Standings(16, [(10, 0), (10, 0), (10, 0), (10, 10)], 16));
        Assert.Equal("la web ha devuelto la clasificación vacía y había 16 filas guardadas; no se ha tocado nada; puede que la web haya cambiado",
            SyncGuards.Standings(0, [], 16));
        Assert.Null(SyncGuards.Standings(0, [], 0));
    }

    [Fact]
    public void A_sanctions_page_that_suddenly_brings_much_less_is_not_applied()
    {
        var stored = Enumerable.Range(1, 10).Select(Resolution).ToList();
        CommitteeMeetingData Meeting(int matchday, int sanctions = 1) => new("Comité de Competición", new DateOnly(2026, 9, 1).AddDays(matchday * 7), matchday, null,
            Enumerable.Range(0, sanctions).Select(_ => new CommitteeSanctionData("C.D. Vallobín", "JUGADOR", "130", "Doble amarilla", 1)).ToList());

        Assert.Null(SyncCommitteeSanctionsHandler.Implausible(stored, Enumerable.Range(1, 11).Select(m => Meeting(m)).ToList()));
        Assert.Null(SyncCommitteeSanctionsHandler.Implausible([], []));
        Assert.Equal("la página no trae ninguna reunión y había 10 guardadas; no se ha tocado nada; puede que la página haya cambiado",
            SyncCommitteeSanctionsHandler.Implausible(stored, []));
        Assert.Equal("la página trae 4 reuniones y había 10 guardadas; no se ha tocado nada; puede que la página haya cambiado",
            SyncCommitteeSanctionsHandler.Implausible(stored, Enumerable.Range(1, 4).Select(m => Meeting(m)).ToList()));
        Assert.Equal("la página no trae ninguna sanción y había guardadas; no se ha tocado nada; puede que la página haya cambiado",
            SyncCommitteeSanctionsHandler.Implausible(stored, Enumerable.Range(1, 10).Select(m => Meeting(m, 0)).ToList()));
    }

    private static CommitteeResolution Resolution(int matchday) => CommitteeResolution.Create(
        Guid.NewGuid(), "asturfutbol", "Comité de Competición", new DateOnly(2026, 9, 1).AddDays(matchday * 7), matchday, null,
        [new CommitteeSanctionData("C.D. Vallobín", "JUGADOR", "130", "Doble amarilla", 1)], Now);
}
