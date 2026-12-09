using Atilen.Application.Common;
using Atilen.Application.Referees;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Competitions;
using Atilen.Domain.Matches;
using Atilen.Domain.Referees;
using static Atilen.Application.Tests.Referees.RefereeFixture;

namespace Atilen.Application.Tests.Referees;

// La lista de árbitros: por categoría, con los grupos juntos y separados en principales y asistentes.
public class RefereeListTests
{
    [Fact]
    public async Task Referees_are_listed_by_category_with_groups_together_and_split_into_main_and_assistant()
    {
        var third = Competition.Create("3ª AsturFútbol – Grupo 1", "3ª AsturFútbol", CompetitionLevel.Regional, 3, "1", "Asturias", null);
        var thirdTwo = Competition.Create("3ª AsturFútbol – Grupo 2", "3ª AsturFútbol", CompetitionLevel.Regional, 3, "2", "Asturias", null);
        var second = Competition.Create("2ª AsturFútbol – Grupo 1", "2ª AsturFútbol", CompetitionLevel.Regional, 2, "1", "Asturias", null);
        var seasons = new[] { third, thirdTwo, second }.Select(c => c.AddSeason("2026-27", new DateOnly(2026, 8, 1), new DateOnly(2027, 6, 30), null)).ToArray();
        var games = seasons.Select(s =>
        {
            var match = Match.Schedule(s.Id, 1, Guid.NewGuid(), Guid.NewGuid(), Now.AddDays(-3), null, null);
            match.RecordResult(2, 1, Now);
            return match;
        }).ToArray();

        var store = new InMemoryRefereeStore();
        var sara = Referee.Create("Ovies García, Sara", null, Now);
        var pepe = Referee.Create("Pepe Pérez", null, Now);
        store.Referees.AddRange([sara, pepe]);
        store.Matches.AddRange(games);
        store.Officials.Add(MatchOfficial.Assign(games[0].Id, sara.Id, OfficialRole.Referee, "asturfutbol", Now));
        store.Officials.Add(MatchOfficial.Assign(games[1].Id, sara.Id, OfficialRole.Referee, "asturfutbol", Now));
        store.Officials.Add(MatchOfficial.Assign(games[2].Id, sara.Id, OfficialRole.AssistantReferee1, "asturfutbol", Now));
        store.Officials.Add(MatchOfficial.Assign(games[0].Id, pepe.Id, OfficialRole.AssistantReferee2, "asturfutbol", Now));
        var rater = new RefereeRater(Guid.NewGuid(), null, null, "Club");
        store.Ratings.Add(RefereeRating.Rate(store.Officials[0], games[0].HomeTeamId, 8, null, rater, Now));
        store.Ratings.Add(RefereeRating.Rate(store.Officials[2], games[2].HomeTeamId, 4, null, rater, Now));

        var competitions = Stub<ICompetitionStore>((method, _) => method == nameof(ICompetitionStore.GetAllAsync)
            ? Task.FromResult<IReadOnlyList<Competition>>([third, thirdTwo, second])
            : Task.FromResult<Competition?>(third));
        Assert.Equal("3a-asturfutbol", RefereeCategories.Key("3ª AsturFútbol"));
        var territories = Stub<ITerritoryStore>((_, _) => Task.FromResult<IReadOnlyList<Territory>>([]));
        var list = new ListRefereesHandler(store, competitions, territories, new PublicDataCache(TimeProvider.System));

        var thirdMain = await list.Handle(new ListRefereesQuery("3a-asturfutbol", OfficialDuty.Main), default);
        var main = Assert.Single(thirdMain.Referees);
        Assert.Equal((sara.Id, "3ª AsturFútbol", 2, 1, 8.0), (main.Id, main.Category, main.Matches, main.Ratings, main.Average));
        Assert.Equal((2, 1, 1, 2), (thirdMain.Category.CompetitionIds.Count, thirdMain.Category.Referees, thirdMain.Category.Assistants, thirdMain.Category.Matches));

        var thirdAll = await list.Handle(new ListRefereesQuery("3ª AsturFútbol"), default);
        Assert.Equal([(sara.Id, OfficialDuty.Main), (pepe.Id, OfficialDuty.Assistant)], thirdAll.Referees.Select(r => (r.Id, r.Duty)));
        var worstFirst = await list.Handle(new ListRefereesQuery("3a-asturfutbol", Sort: RefereeSort.Average, Order: SortOrder.Asc), default);
        Assert.Equal([sara.Id, pepe.Id], worstFirst.Referees.Select(r => r.Id));
        var byName = await list.Handle(new ListRefereesQuery("3a-asturfutbol", Sort: RefereeSort.Name), default);
        var firstByName = await list.Handle(new ListRefereesQuery("3a-asturfutbol", Sort: RefereeSort.Name, Take: 1), default);
        Assert.Equal(byName.Referees[0], Assert.Single(firstByName.Referees));
        Assert.Equal((SortOrder.Asc, pepe.Id), (byName.Order, byName.Referees[0].Id));

        var asAssistant = Assert.Single((await list.Handle(new ListRefereesQuery("2a-asturfutbol", OfficialDuty.Assistant), default)).Referees);
        Assert.Equal((sara.Id, 1, 4.0), (asAssistant.Id, asAssistant.Ratings, asAssistant.Average));
        Assert.Empty((await list.Handle(new ListRefereesQuery("2a-asturfutbol", Search: "pepe"), default)).Referees);
        Assert.Single((await list.Handle(new ListRefereesQuery("3a-asturfutbol", Search: "PEREZ"), default)).Referees);

        var unknown = await Assert.ThrowsAsync<NotFoundException>(() => list.Handle(new ListRefereesQuery("juveniles"), default));
        Assert.Equal(ErrorCode.RefereeCategoryNotFound, unknown.Code);

        var categories = await new ListRefereeCategoriesHandler(store, competitions, territories, new PublicDataCache(TimeProvider.System)).Handle(new ListRefereeCategoriesQuery(), default);
        Assert.Equal(["2a-asturfutbol", "3a-asturfutbol"], categories.Select(c => c.Key));
        var thirdCategory = categories[1];
        Assert.Equal((1, 1, 2, 1), (thirdCategory.Referees, thirdCategory.Assistants, thirdCategory.Matches, thirdCategory.Ratings));
        Assert.Equal([third.Id, thirdTwo.Id], thirdCategory.CompetitionIds);
        Assert.Equal((Territory.AsturiasId, "Asturias", TerritoryKind.Regional), (thirdCategory.Territory.Id, thirdCategory.Territory.Name, thirdCategory.Territory.Kind));
    }
}
