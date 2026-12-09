using System.Text;
using Atilen.Application.Competitions;
using Atilen.Domain.Common;
using Atilen.Domain.Competitions;
using Atilen.Domain.Referees;
using FluentValidation;

namespace Atilen.Application.Referees;

// La categoría de la liga de un partido, con sus grupos juntos: un árbitro de «3ª AsturFútbol» pita en cualquiera de ellos.
internal sealed record RefereeCategory(string Key, string Name, CompetitionLevel Level, int Tier, TerritoryDto Territory);

internal static class RefereeCategories
{
    // «3ª AsturFútbol» → «3a-asturfutbol»: legible en la URL y la misma mientras no cambie el nombre de la categoría.
    public static string Key(string category)
    {
        var builder = new StringBuilder();
        foreach (var ch in NameNormalizer.Normalize(category.Replace('ª', 'a').Replace('º', 'o')))
        {
            if (char.IsAsciiLetterOrDigit(ch)) builder.Append(ch);
            else if (builder.Length > 0 && builder[^1] != '-') builder.Append('-');
        }
        return builder.ToString().TrimEnd('-');
    }

    public static async Task<Dictionary<Guid, RefereeCategory>> BySeasonAsync(
        ICompetitionStore competitions, ITerritoryStore territories, CancellationToken cancellationToken)
    {
        var byId = (await territories.GetAllAsync(cancellationToken)).ToDictionary(t => t.Id);
        var map = new Dictionary<Guid, RefereeCategory>();
        foreach (var competition in await competitions.GetAllAsync(cancellationToken))
        {
            var category = Of(competition, byId);
            foreach (var season in competition.Seasons) map[season.Id] = category;
        }
        return map;
    }

    public static RefereeCategory Of(Competition competition, IReadOnlyDictionary<Guid, Territory> territories) =>
        new(Key(competition.Category), competition.Category, competition.Level, competition.Tier, TerritoryDto.Of(competition.TerritoryId, territories));

    public static IOrderedEnumerable<T> Ordered<T>(IEnumerable<T> items, Func<T, RefereeCategory> category) =>
        items.OrderBy(x => category(x).Level).ThenBy(x => category(x).Tier).ThenBy(x => category(x).Name, StringComparer.Ordinal);

    public static RefereeCategoryDto ToDto(RefereeCategory category, IReadOnlyList<Appearance> items, IReadOnlyList<Guid> competitionIds)
    {
        int People(OfficialDuty duty) => items.Where(a => a.Duty == duty).Select(a => a.RefereeId).Distinct().Count();
        return new RefereeCategoryDto(
            category.Key, category.Name, category.Level, category.Tier, category.Territory, People(OfficialDuty.Main), People(OfficialDuty.Assistant),
            items.Select(a => a.MatchId).Distinct().Count(), items.Sum(a => a.Scored), competitionIds);
    }
}
