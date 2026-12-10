using System.Globalization;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Common;
using Atilen.Application.Search;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Passes;
using Atilen.Domain.Players;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;

namespace Atilen.Application.Passes;

// Una cuenta a la que se puede mandar el pase: su perfil, su cuenta de acceso (la única que podrá canjearlo) y lo que
// explica por qué sale (sus equipos o cómo trató ya con quien manda el pase).
internal sealed record PassRecipient(PassRecipientKind Kind, Guid Id, Guid UserId, string Name, IReadOnlyList<Guid> TeamIds, string? Contact)
{
    // Como la ve el club en sus listas, igual que a quien pide o canjea (PassContext.AccountNameAsync).
    public string AccountName => PassContext.AccountName(Kind, Name);
}

internal sealed record PassRecipientSources(
    IClubStore Clubs,
    ICoachStore Coaches,
    IPlayerStore Players,
    ICoachAppointmentStore Appointments,
    ISquadStore Squads,
    IMatchPassStore Passes,
    IMatchPassRequestStore Requests,
    ITeamStore Teams);

// A quién se puede mandar un pase de una plantilla, sin enseñar a nadie nada que hoy no vea: los clubes y los técnicos
// con perfil (los mismos que encuentra cualquiera en el buscador), los jugadores con cuenta de las plantillas que lleva
// quien lo manda (el club, las de sus equipos; el técnico, aquellas en cuyo cuerpo técnico está hoy; sin los que causaron
// baja) y quien ya trató con él: pidió acceso al club, o canjeó o recibió uno de sus pases (su nombre ya sale en sus
// listas). Nunca quien ya ve lo interno de esa plantilla (su club, su cuerpo técnico de hoy y sus jugadores), que no lo
// necesita, ni la propia cuenta. Al generar el pase se comprueba con la misma lista.
internal static class PassRecipients
{
    public const int MinQueryLetters = 2;
    public const int Shown = 20;

    public static async Task<IReadOnlyList<PassRecipientDto>> SearchAsync(
        Squad squad, Club owner, string? query, ICurrentUser user, PassRecipientSources sources, TimeProvider clock, CancellationToken cancellationToken)
    {
        var terms = SearchText.QueryTokens(query);
        if (terms.Sum(t => t.Length) < MinQueryLetters) return [];

        var names = StringComparer.Create(CultureInfo.GetCultureInfo("es-ES"), true);
        var found = (await CandidatesAsync(squad, owner, user, sources, clock, cancellationToken))
            .Select(c => (Recipient: c, Score: Score(terms, c.Name)))
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Recipient.Name, names)
            .Take(Shown)
            .Select(x => x.Recipient)
            .ToList();

        var teamNames = (await sources.Teams.GetByIdsAsync(found.SelectMany(r => r.TeamIds).Distinct(), cancellationToken))
            .ToDictionary(t => t.Id, t => t.Name);
        return found.Select(r => new PassRecipientDto(r.Kind, r.Id, r.Name, Detail(r, teamNames))).ToList();
    }

    // La cuenta elegida al generar el pase: tiene que salir en el buscador; si no, por qué no.
    public static async Task<PassRecipient> CheckAsync(
        Squad squad, Club owner, PassRecipientRef to, ICurrentUser user, PassRecipientSources sources, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (IsInsider(squad, owner, to.Kind, to.Id, SquadAccess.Today(clock)))
            throw new ConflictException(ErrorCode.PassRecipientInside);

        return (await CandidatesAsync(squad, owner, user, sources, clock, cancellationToken)).FirstOrDefault(c => c.Kind == to.Kind && c.Id == to.Id)
            ?? throw new ConflictException(ErrorCode.PassRecipientNotAllowed);
    }

    private static async Task<IReadOnlyList<PassRecipient>> CandidatesAsync(
        Squad squad, Club owner, ICurrentUser user, PassRecipientSources sources, TimeProvider clock, CancellationToken cancellationToken)
    {
        var today = SquadAccess.Today(clock);
        var found = new Dictionary<(PassRecipientKind, Guid), PassRecipient>();
        void Add(PassRecipientKind kind, Guid id, Guid userId, string name, IReadOnlyList<Guid> teamIds, string? contact)
        {
            if (userId == user.UserId || IsInsider(squad, owner, kind, id, today)) return;
            found.TryAdd((kind, id), new PassRecipient(kind, id, userId, name, teamIds, contact));
        }

        var managed = await ManagedSquadsAsync(user, sources, today, cancellationToken);
        var playerTeams = managed
            .SelectMany(s => s.Players.Where(p => p.IsActive && p.PlayerId is not null).Select(p => (PlayerId: p.PlayerId!.Value, s.TeamId)))
            .GroupBy(x => x.PlayerId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<Guid>)g.Select(x => x.TeamId).Distinct().ToList());
        foreach (var player in (await sources.Players.GetByIdsAsync(playerTeams.Keys, cancellationToken)).Where(p => !p.IsDeleted))
            Add(PassRecipientKind.Player, player.Id, player.UserId, player.DisplayName, playerTeams[player.Id], null);

        foreach (var club in (await sources.Clubs.GetAllAsync(cancellationToken)).Where(c => !c.IsClosed))
            Add(PassRecipientKind.Club, club.Id, club.UserId, club.Name, [], null);

        // Sus equipos de hoy, como en el buscador (los nombramientos vigentes).
        var appointments = await sources.Appointments.GetRedeemedAsync(cancellationToken);
        var coachTeams = appointments
            .GroupBy(a => a.CoachId!.Value)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<Guid>)g.Where(a => a.RevokedAt is null && today >= a.ValidFrom && today <= a.ValidUntil).Select(a => a.TeamId).Distinct().ToList());
        foreach (var coach in (await sources.Coaches.GetByIdsAsync(coachTeams.Keys, cancellationToken)).Where(c => !c.IsDeleted))
            Add(PassRecipientKind.Coach, coach.Id, coach.UserId, coach.DisplayName, coachTeams[coach.Id], null);

        var contacts = await ContactsAsync(user, sources, cancellationToken);
        if (contacts.Count > 0)
        {
            foreach (var club in (await sources.Clubs.GetByUserIdsAsync(contacts.Keys, cancellationToken)).Where(c => !c.IsClosed))
                Add(PassRecipientKind.Club, club.Id, club.UserId, club.Name, [], contacts[club.UserId]);
            foreach (var coach in (await sources.Coaches.GetByUserIdsAsync(contacts.Keys, cancellationToken)).Where(c => !c.IsDeleted))
                Add(PassRecipientKind.Coach, coach.Id, coach.UserId, coach.DisplayName, [], contacts[coach.UserId]);
            foreach (var player in (await sources.Players.GetByUserIdsAsync(contacts.Keys, cancellationToken)).Where(p => !p.IsDeleted))
                Add(PassRecipientKind.Player, player.Id, player.UserId, player.DisplayName, [], contacts[player.UserId]);
        }

        return found.Values.ToList();
    }

    // Las plantillas que lleva quien manda el pase, como en el «Generar» de «Mis pases» (ListGiveableMatchesHandler).
    private static async Task<IReadOnlyList<Squad>> ManagedSquadsAsync(ICurrentUser user, PassRecipientSources sources, DateOnly today, CancellationToken cancellationToken)
    {
        if (user.ClubId is { } clubId)
        {
            var club = await sources.Clubs.GetByIdAsync(clubId, cancellationToken);
            return club is null || club.Teams.Count == 0 ? [] : await sources.Squads.GetByTeamIdsAsync(club.Teams.Select(t => t.TeamId), cancellationToken);
        }

        if (user.CoachId is { } coachId)
            return (await sources.Squads.GetByCoachAsync(coachId, today, cancellationToken)).Where(s => s.CanGrantAccess(coachId, today)).ToList();

        return [];
    }

    // Quien ya trató con quien manda el pase, con su nombre ya en sus listas: al club, quien le pidió acceso y quien canjeó
    // o recibió alguno de los pases de sus equipos; al técnico, quien canjeó o recibió uno de los suyos.
    private static async Task<IReadOnlyDictionary<Guid, string>> ContactsAsync(ICurrentUser user, PassRecipientSources sources, CancellationToken cancellationToken)
    {
        var contacts = new Dictionary<Guid, string>();
        IReadOnlyList<MatchPass> given;
        if (user.ClubId is { } clubId)
        {
            foreach (var request in await sources.Requests.GetByClubAsync(clubId, cancellationToken))
                contacts.TryAdd(request.RequesterUserId, "pidió acceso");
            given = await sources.Passes.GetByClubAsync(clubId, cancellationToken);
        }
        else if (user.CoachId is { } coachId)
        {
            given = await sources.Passes.GetCreatedByCoachAsync(coachId, cancellationToken);
        }
        else
        {
            return contacts;
        }

        foreach (var pass in given)
        {
            if (pass.RedeemedByUserId is { } redeemer) contacts.TryAdd(redeemer, "canjeó un pase");
            if (pass.ForUserId is { } target) contacts.TryAdd(target, "recibió un pase");
        }

        return contacts;
    }

    private static bool IsInsider(Squad squad, Club owner, PassRecipientKind kind, Guid id, DateOnly today) => kind switch
    {
        PassRecipientKind.Club => id == owner.Id,
        PassRecipientKind.Coach => squad.IsStaff(id, today),
        PassRecipientKind.Player => squad.IsMember(id),
        _ => false,
    };

    // Cuánto se parece el nombre a lo escrito, con la misma tolerancia que el buscador (prefijos y erratas). Cada palabra
    // que distingue algo tiene que estar; lo que empieza igual que lo escrito va primero.
    private static double Score(string[] terms, string name)
    {
        var words = SearchText.Tokens(name);
        if (words.Length == 0) return 0;

        var total = 0.0;
        var anyRequired = terms.Any(t => !SearchText.IsGeneric(t));
        foreach (var term in terms)
        {
            var best = words.Max(w => SearchText.Similarity(term, w));
            if (best <= 0 && (!anyRequired || !SearchText.IsGeneric(term))) return 0;
            total += best;
        }

        return string.Join(' ', words).StartsWith(string.Join(' ', terms), StringComparison.Ordinal) ? total + 0.5 : total;
    }

    private static string Detail(PassRecipient recipient, IReadOnlyDictionary<Guid, string> teamNames)
    {
        var label = recipient.Kind switch
        {
            PassRecipientKind.Coach => "Técnico",
            PassRecipientKind.Player => "Jugador",
            _ => "Club",
        };
        var teams = recipient.TeamIds.Select(id => teamNames.GetValueOrDefault(id)).OfType<string>().ToList();
        if (teams.Count > 0)
            return $"{label} · {string.Join(", ", teams.Take(2))}{(teams.Count > 2 ? $" y {teams.Count - 2} más" : "")}";
        return recipient.Kind != PassRecipientKind.Club && recipient.Contact is { } contact ? $"{label} · {contact}" : label;
    }
}
