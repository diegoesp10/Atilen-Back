using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Push;
using Atilen.Domain.Alerts;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Push;
using static Atilen.Application.Tests.PushNotifications.PushWorld;

namespace Atilen.Application.Tests.PushNotifications;

// Qué avisos llegan al móvil y qué enseñan: los que elige cada tipo de cuenta, los silenciados y la pantalla de
// bloqueo.
public class PushMessageTests
{
    [Fact]
    public void Muted_kinds_still_reach_the_bell_but_not_the_phone()
    {
        var settings = PushSettings.For(Guid.NewGuid());
        Assert.True(settings.Wants(AlertKind.MatchCallUp));

        settings.Set(AlertKind.MatchNotCalledUp, false);
        settings.Set(AlertKind.TrainingCall, false);
        settings.Set(AlertKind.TrainingCall, false);
        Assert.Equal("MatchNotCalledUp,TrainingCall", settings.MutedKinds);
        Assert.False(settings.Wants(AlertKind.TrainingCall));
        Assert.True(settings.Wants(AlertKind.MatchCallUp));

        settings.Set(AlertKind.TrainingCall, true);
        Assert.Equal("MatchNotCalledUp", settings.MutedKinds);
        Assert.Equal(ErrorCode.PushKindInvalid, Assert.Throws<DomainException>(() => settings.Set((AlertKind)99, false)).Code);
    }

    [Fact]
    public void The_lock_screen_shows_neither_health_nor_what_the_player_tells_about_himself()
    {
        var squad = Guid.NewGuid();
        var injury = Alert.ForCoach(Guid.NewGuid(), AlertKind.InjuryProposal, "injury-proposal:1", "Pelayo Suárez: posible lesión",
            "La crónica del partido Vallobín - Covadonga (29/11) cuenta que se lesionó: «se retiró con molestias en el tobillo».",
            $"/plantillas/{squad}#lesiones", null, Now);
        var absence = Alert.ForClub(Guid.NewGuid(), AlertKind.TrainingAbsence, "training-absence:1:639000000000000000", "Pelayo Suárez falta al entrenamiento",
            "Pelayo Suárez avisa de que no va al entrenamiento del 03/12 19:00 (Táctica) de Vallobín. Motivo: tengo gripe.", "/plantillas/x/agenda", null, Now);
        var callUp = Alert.ForPlayer(Guid.NewGuid(), AlertKind.MatchCallUp, "callup:m:p:639000000000000001", "Convocado: Vallobín - Covadonga",
            "Te han convocado. Firma la convocatoria.", null, null, Now);

        var injuryPush = PushContent.For(injury);
        Assert.DoesNotContain("Pelayo", injuryPush.Title + injuryPush.Body);
        Assert.DoesNotContain("tobillo", injuryPush.Body);
        Assert.Equal($"/plantillas/{squad}#lesiones", injuryPush.Url);
        Assert.Equal(injury.Id, injuryPush.AlertId);

        var absencePush = PushContent.For(absence);
        Assert.DoesNotContain("gripe", absencePush.Body);
        Assert.Equal("training-absence:1", absencePush.Tag);

        var callUpPush = PushContent.For(callUp);
        Assert.Equal(callUp.Message, callUpPush.Body);
        Assert.Equal("/", callUpPush.Url);
        Assert.Equal("callup:m:p", callUpPush.Tag);
    }

    [Fact]
    public void Each_account_type_chooses_among_the_alerts_it_can_get()
    {
        Assert.Contains(PushKinds.For(AccountType.Player), k => k.Kind == AlertKind.MatchCallUp);
        Assert.DoesNotContain(PushKinds.For(AccountType.Player), k => k.Kind == AlertKind.TrainingAbsence);
        Assert.Contains(PushKinds.For(AccountType.Coach), k => k.Kind == AlertKind.InjuryProposal);
        Assert.DoesNotContain(PushKinds.For(AccountType.Coach), k => k.Kind == AlertKind.PassRequest);
        Assert.Contains(PushKinds.For(AccountType.Club), k => k.Kind == AlertKind.PassRequest);
        Assert.Empty(PushKinds.For(null));
        // Todos los tipos de aviso llegan a alguna cuenta.
        var all = new[] { AccountType.Player, AccountType.Coach, AccountType.Club }.SelectMany(t => PushKinds.For(t)).Select(k => k.Kind).ToHashSet();
        Assert.All(Enum.GetValues<AlertKind>(), kind => Assert.Contains(kind, all));
    }
}
