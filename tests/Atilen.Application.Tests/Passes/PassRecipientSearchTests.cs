using Atilen.Application.Common;
using Atilen.Application.Passes;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Passes;
using static Atilen.Application.Tests.Passes.MyPassesFixture;

namespace Atilen.Application.Tests.Passes;

// Mandar el pase a una cuenta: a quién se puede buscar y a quién no se manda.
public class PassRecipientSearchTests
{
    [Fact]
    public async Task Looking_for_whom_to_send_a_pass_shows_only_who_the_sender_already_sees_and_never_the_squad_itself()
    {
        var f = new MyPassesFixture();
        var lucia = f.AddSquadB();

        Assert.Equal([(PassRecipientKind.Club, f.RivalClub.Id, "Real Titánico", "Club")], Rows(await f.Search(f.CoachUser, "titan")));
        Assert.Equal([(PassRecipientKind.Coach, f.Scout.Id, "Ana Ojeda", "Técnico · Real Titánico")], Rows(await f.Search(f.CoachUser, "ojeda")));
        Assert.Equal([(PassRecipientKind.Player, lucia.Id, "Lucía Prado", "Jugador · CD Vallobín B")], Rows(await f.Search(f.CoachUser, "prado")));
        // Canjeó uno de sus pases: su nombre ya sale en su lista, aunque no tenga perfil público.
        Assert.Equal([(PassRecipientKind.Coach, f.Analyst.Id, "Analista Llanes", "Técnico · canjeó un pase")], Rows(await f.Search(f.CoachUser, "llanes")));

        // Quien ya ve lo interno de la plantilla (su club, su cuerpo técnico y sus jugadores), nunca; ni la propia cuenta.
        Assert.Empty(await f.Search(f.CoachUser, "vallobin"));
        Assert.Empty(await f.Search(f.CoachUser, "prieto"));
        Assert.Empty(await f.Search(f.CoachUser, "blanco"));
        Assert.Empty(await f.Search(f.CoachUser, "pelayo"));
        // Ni lo que hoy no ve: un jugador de otro equipo o un técnico sin perfil con el que no ha tratado.
        Assert.Empty(await f.Search(f.CoachUser, "cuesta"));
        Assert.Empty(await f.Search(f.CoachUser, "sinperfil"));
        Assert.Empty(await f.Search(f.CoachUser, "a"));
    }

    [Fact]
    public async Task The_club_also_finds_who_asked_it_for_access_and_the_players_of_all_its_squads()
    {
        var f = new MyPassesFixture();
        var lucia = f.AddSquadB();
        var nora = f.AddPlayer("Nora Cimadevilla");
        f.Requests.Add(MatchPassRequest.Create(f.Squad.Id, f.Team.Id, f.Played.Id, f.Club.Id, nora.UserId, "Nora Cimadevilla (jugador)", true, false, null, Now.AddDays(-1)));

        Assert.Equal([(PassRecipientKind.Player, nora.Id, "Nora Cimadevilla", "Jugador · pidió acceso")], Rows(await f.Search(f.ClubUser, "cimadevilla")));
        Assert.Equal([lucia.Id], (await f.Search(f.ClubUser, "lucia")).Select(r => r.Id));
        // Las solicitudes llegan al club: el técnico no las ve.
        Assert.Empty(await f.Search(f.CoachUser, "cimadevilla"));

        var outsider = await Assert.ThrowsAsync<ForbiddenException>(() => f.Search(f.RivalClubUser, "lucia"));
        Assert.Equal(ErrorCode.SquadManagersOnly, outsider.Code);
    }

    [Fact]
    public async Task A_pass_is_not_sent_to_whoever_already_sees_the_squad_nor_to_an_account_the_search_does_not_show()
    {
        var f = new MyPassesFixture();

        foreach (var (kind, id) in new[] { (PassRecipientKind.Club, f.Club.Id), (PassRecipientKind.Coach, f.OtherCoachId), (PassRecipientKind.Player, f.Member.Id) })
            Assert.Equal(ErrorCode.PassRecipientInside, (await Assert.ThrowsAsync<ConflictException>(() => f.Send(f.CoachUser, kind, id))).Code);

        foreach (var (kind, id) in new[] { (PassRecipientKind.Player, f.RivalPlayer.Id), (PassRecipientKind.Coach, f.NoProfile.Id), (PassRecipientKind.Club, Guid.NewGuid()) })
            Assert.Equal(ErrorCode.PassRecipientNotAllowed, (await Assert.ThrowsAsync<ConflictException>(() => f.Send(f.CoachUser, kind, id))).Code);

        Assert.Empty(f.Added);
        Assert.Empty(f.Alerts);
    }

    private static IEnumerable<(PassRecipientKind, Guid, string, string)> Rows(IReadOnlyList<PassRecipientDto> found) =>
        found.Select(r => (r.Kind, r.Id, r.Name, r.Detail));
}
