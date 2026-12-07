using Atilen.Application.OfficialSheets;
using Atilen.Domain.Common;
using Atilen.Domain.Players;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;

namespace Atilen.Application.Squads.FederationRoster;

// Una persona con ficha en la federación que no está en la plantilla.
internal sealed record FederationCandidate(
    string FullName, string NormalizedName, Position? SuggestedPosition, Guid? RosterEntryId, string? PossibleMatch, bool GivenNameOnly);

// Una persona de la federación que encaja con una ficha de la plantilla que también encaja con otra: no se sabe si ya
// está, así que no se propone.
internal sealed record FederationUnclear(string FullName, SquadPlayer Player);

internal sealed record FederationRosterComparisonResult(
    int Published, int AlreadyIn, IReadOnlyList<FederationCandidate> New, IReadOnlyList<SquadPlayer> Left, IReadOnlyList<FederationUnclear> Unclear);

// Qué fichas de la federación faltan en la plantilla. La misma persona nunca da una segunda ficha: se cruza como el acta
// oficial con la plantilla (PersonName.SamePerson, con la vuelta a «APELLIDOS, NOMBRE», y por apellidos, que es lo que
// no cambia: «Nacho Cabal» es «CABAL GONZALEZ, IGNACIO»), también con el nombre de su ficha publicada si el club le
// cambió el suyo, y por descarte cuando una ficha de la plantilla encaja con dos personas. Quien está «De baja» no
// vuelve a entrar: se reincorpora. Ante la duda (un apodo que solo comparte apellido, un nombre de pila suelto, una
// ficha que vale para dos) se avisa y no se propone: mejor una ficha de menos que la misma persona dos veces.
internal static class FederationRosterComparison
{
    // Primer apellido y, además, el segundo o el nombre de pila (SheetMatcher.SurnameScore): lo que cuenta en el acta.
    private const double SameBySurnames = 0.7;

    private sealed record FederationPerson(string Raw, string FullName, string NormalizedName, string? FirstSurname, bool GivenNameOnly);

    public static FederationRosterComparisonResult Compare(
        IEnumerable<string> published, IReadOnlyCollection<SquadPlayer> squadPlayers, IReadOnlyCollection<RosterEntry> roster)
    {
        var people = Distinct(published);
        var cards = UsableCards(people, squadPlayers, roster);
        var active = squadPlayers.Where(p => p.IsActive).ToList();
        var matches = people.ToDictionary(person => person, person => active.Where(p => Same(person, p, cards)).ToList());

        var (resolved, assigned) = ByElimination(people, matches);

        var left = new List<SquadPlayer>();
        var unclear = new List<FederationUnclear>();
        var pending = new List<FederationPerson>();
        foreach (var person in people.Where(p => !resolved.Contains(p)))
        {
            if (matches[person].FirstOrDefault() is { } shared)
                unclear.Add(new FederationUnclear(person.FullName, shared));
            else if (squadPlayers.Where(p => !p.IsActive).FirstOrDefault(p => Same(person, p, cards)) is { } former)
            {
                if (!left.Contains(former)) left.Add(former);
            }
            else
                pending.Add(person);
        }

        var publishedCards = PublishedCards(pending, roster, squadPlayers);
        var unmatched = active.Where(p => !assigned.Contains(p.Id) && unclear.All(u => u.Player != p)).ToList();
        var candidates = pending
            .Select(person =>
            {
                var card = publishedCards.GetValueOrDefault(person);
                var lookalike = person.GivenNameOnly || person.FirstSurname is not { } surname
                    ? null
                    : unmatched.FirstOrDefault(p => PersonName.Words(p.NormalizedName).Skip(1).Contains(surname));
                return new FederationCandidate(person.FullName, person.NormalizedName, card?.Position, card?.Main.Id, lookalike?.FullName, person.GivenNameOnly);
            })
            .ToList();

        return new FederationRosterComparisonResult(people.Count, resolved.Count, candidates, left, unclear);
    }

    // Ya está quien tiene en la plantilla una ficha que solo encaja con él. Al apartar las que ya tienen dueño, otra
    // puede quedar con un solo candidato, así que se repite hasta que no cambia nada.
    private static (HashSet<FederationPerson> Resolved, HashSet<Guid> Assigned) ByElimination(
        IReadOnlyList<FederationPerson> people, IReadOnlyDictionary<FederationPerson, List<SquadPlayer>> matches)
    {
        var resolved = new HashSet<FederationPerson>();
        var assigned = new HashSet<Guid>();
        bool progress;
        do
        {
            progress = false;
            var open = people.Where(p => !resolved.Contains(p)).ToList();
            foreach (var person in open)
            {
                var own = matches[person]
                    .Where(player => !assigned.Contains(player.Id))
                    .Where(player => open.Count(other => !resolved.Contains(other) && matches[other].Contains(player)) == 1)
                    .ToList();
                if (own.Count == 0) continue;

                resolved.Add(person);
                assigned.UnionWith(own.Select(p => p.Id));
                progress = true;
            }
        }
        while (progress);

        return (resolved, assigned);
    }

    // La federación no repite a nadie, pero por si acaso: una persona, una vez, con su nombre más completo.
    private static List<FederationPerson> Distinct(IEnumerable<string> published)
    {
        var people = new List<FederationPerson>();
        foreach (var raw in published.Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r.Trim()))
        {
            var person = Read(raw);
            if (person.NormalizedName.Length == 0) continue;

            var index = people.FindIndex(p => p.NormalizedName == person.NormalizedName || PersonName.SamePerson(p.NormalizedName, person.NormalizedName));
            if (index < 0) people.Add(person);
            else if (PersonName.Words(person.NormalizedName).Length > PersonName.Words(people[index].NormalizedName).Length) people[index] = person;
        }
        return people;
    }

    private static FederationPerson Read(string raw)
    {
        var fullName = PersonName.DisplayFromSheet(raw);
        var normalized = NameNormalizer.Normalize(fullName);
        var comma = raw.IndexOf(',');
        var firstSurname = comma > 0 ? PersonName.Words(NameNormalizer.Normalize(raw[..comma])).FirstOrDefault() : null;
        return new FederationPerson(raw, fullName, normalized, firstSurname is { Length: >= 3 } ? firstSurname : null,
            comma <= 0 && PersonName.Words(normalized).Length == 1);
    }

    // Un nombre de pila suelto (la federación no publica más de un menor) vale contra el nombre de pila de la ficha.
    private static bool Same(FederationPerson person, SquadPlayer player, IReadOnlyDictionary<Guid, RosterEntry> cards)
    {
        if (person.GivenNameOnly)
            return PersonName.Words(player.NormalizedName).FirstOrDefault() == person.NormalizedName;

        return SameName(person, player.NormalizedName)
            || player.RosterEntryId is { } entryId && cards.TryGetValue(entryId, out var card) && SameName(person, card.NormalizedName);
    }

    private static bool SameName(FederationPerson person, string normalizedName) =>
        PersonName.SameAsSheet(person.Raw, normalizedName)
        || SheetMatcher.SurnameScore(SheetMatcher.Tokens(normalizedName), person.Raw, null, null) >= SameBySurnames;

    // Las fichas publicadas enlazadas a la plantilla que sirven para reconocer a alguien a quien el club cambió el nombre
    // («Tito»): solo las que encajan con una sola persona de la federación («Pablo García» valdría para dos).
    private static Dictionary<Guid, RosterEntry> UsableCards(
        IReadOnlyList<FederationPerson> people, IReadOnlyCollection<SquadPlayer> squadPlayers, IReadOnlyCollection<RosterEntry> roster)
    {
        var linked = squadPlayers.Where(p => p.RosterEntryId is not null).Select(p => p.RosterEntryId!.Value).ToHashSet();
        return roster
            .Where(e => linked.Contains(e.Id) && people.Count(person => !person.GivenNameOnly && SameName(person, e.NormalizedName)) == 1)
            .ToDictionary(e => e.Id);
    }

    // La ficha publicada de cada persona nueva, para proponer su posición y enlazarla: solo si casan una con otra y con
    // nadie más, y si ninguna ficha de la plantilla la tiene ya.
    private static Dictionary<FederationPerson, RosterPerson> PublishedCards(
        IReadOnlyList<FederationPerson> pending, IReadOnlyCollection<RosterEntry> roster, IReadOnlyCollection<SquadPlayer> squadPlayers)
    {
        var taken = squadPlayers.Where(p => p.RosterEntryId is not null).Select(p => p.RosterEntryId!.Value).ToHashSet();
        var free = RosterPeople.Group(roster).Where(r => !r.Entries.Any(e => taken.Contains(e.Id))).ToList();

        bool Fits(FederationPerson person, RosterPerson card) =>
            !person.GivenNameOnly && card.Entries.Any(e => SameName(person, e.NormalizedName));

        var cards = new Dictionary<FederationPerson, RosterPerson>();
        foreach (var person in pending)
        {
            var fitting = free.Where(card => Fits(person, card)).Take(2).ToList();
            if (fitting.Count == 1 && pending.Count(other => Fits(other, fitting[0])) == 1)
                cards[person] = fitting[0];
        }
        return cards;
    }
}
