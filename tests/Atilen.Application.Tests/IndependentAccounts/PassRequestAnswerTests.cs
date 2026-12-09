using Atilen.Domain.Alerts;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Players;

namespace Atilen.Application.Tests.IndependentAccounts;

// La respuesta del club a la solicitud de pase de una cuenta sin club.
public class PassRequestAnswerTests : IndependentAccountTestBase
{
    // Sin club, lo detallado de un partido llega con un pase: la respuesta del club a la solicitud va a la campanita de
    // quien la pidió (jugador, técnico o club), con lo que le da de verdad.
    [Fact]
    public async Task A_player_without_club_hears_that_the_club_accepted_the_pass_request()
    {
        var scene = new PassScene();
        var player = Player.Register(Guid.NewGuid(), "Nora Álvarez", Position.Midfielder, null, Now);
        scene.Players.Add(player);

        await scene.Approve(scene.Ask(player.UserId, sheet: true, video: true), sheet: true);

        var alert = Assert.Single(scene.Alerts);
        Assert.Equal((AlertKind.PassRequestAnswered, player.Id, null, null), (alert.Kind, alert.PlayerId, alert.CoachId, alert.ClubId));
        Assert.Equal(("Solicitud de acceso aceptada", "/mis-pases?tab=por-canjear"), (alert.Title, alert.Link));
        Assert.StartsWith("CD Vallobín acepta tu solicitud: puedes ver el acta interna del CD Vallobín - Real Titánico. Canjea el pase", alert.Message);
    }

    [Fact]
    public async Task A_coach_without_club_hears_that_the_club_rejected_the_pass_request()
    {
        var scene = new PassScene();
        var coach = Coach.Register(Guid.NewGuid(), "Marta Prieto", Now);
        scene.Coaches.Add(coach);

        await scene.Reject(scene.Ask(coach.UserId, sheet: false, video: true));

        var alert = Assert.Single(scene.Alerts);
        Assert.Equal((AlertKind.PassRequestAnswered, null, coach.Id, null), (alert.Kind, alert.PlayerId, alert.CoachId, alert.ClubId));
        Assert.Equal(("Solicitud de acceso rechazada", "/mis-pases?tab=solicitudes"), (alert.Title, alert.Link));
        Assert.Equal("CD Vallobín ha rechazado tu solicitud para ver el vídeo del CD Vallobín - Real Titánico.", alert.Message);
    }

    [Fact]
    public async Task Another_club_gets_the_answer_and_an_account_without_profile_gets_none()
    {
        var scene = new PassScene();
        var rival = Club.Register(Guid.NewGuid(), "Real Titánico", Now);
        scene.OtherClubs.Add(rival);

        await scene.Approve(scene.Ask(rival.UserId), sheet: true);
        await scene.Reject(scene.Ask(Guid.NewGuid()));

        var alert = Assert.Single(scene.Alerts);
        Assert.Equal((null, null, rival.Id), (alert.PlayerId, alert.CoachId, alert.ClubId));
    }
}
