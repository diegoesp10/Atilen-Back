using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Common;
using Atilen.Application.Trainings;
using Atilen.Domain.Alerts;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Matches;
using Atilen.Domain.Players;
using Atilen.Domain.Trainings;
using static Atilen.Application.Tests.Trainings.TrainingFixture;

namespace Atilen.Application.Tests.Trainings;

// La convocatoria publicada: el aviso a cada jugador, sus respuestas, lo que ve el cuerpo técnico, el reenvío y
// el aviso de convocatoria corta.
public class CallUpTests
{
    private static readonly string[] ExtraPlayers = ["Iyán García", "Telmo Álvarez", "Xurde López", "Roi Martínez", "Bruno Díaz"];

    [Fact]
    public async Task Publishing_the_call_up_tells_each_player_with_an_account_whether_he_goes()
    {
        var f = new TrainingFixture();

        var dto = await f.SaveCallUp().Handle(new(f.Squad.Id, f.Upcoming.Id, [f.Pelayo.Id], f.Upcoming.KickoffAt.AddHours(-2), null, "Puerta del campo", null, Publish: true), default);

        Assert.Equal(CallUpStatus.Published, dto.Status);
        // Pendientes: los convocados que aún no han contestado; el que no va solo se da por enterado.
        Assert.Equal((1, 1, 0), (dto.Counts.Called, dto.Counts.Pending, dto.Counts.Acknowledged));
        var called = Assert.Single(f.Alerts, a => a.PlayerId == f.PelayoAccount.Id);
        var notCalled = Assert.Single(f.Alerts, a => a.PlayerId == f.NelAccount.Id);
        Assert.Equal((AlertKind.MatchCallUp, "/mi-agenda/convocatorias"), (called.Kind, called.Link));
        Assert.StartsWith("Vas convocado: CD Vallobín - Real Titánico", called.Title);
        Assert.Contains("Cita: ", called.Message);
        Assert.Equal(AlertKind.MatchNotCalledUp, notCalled.Kind);
        Assert.StartsWith("No vas convocado", notCalled.Title);
        // Xuan no tiene cuenta: no hay a quién avisar, pero su línea queda marcada como notificada.
        Assert.Equal(2, f.PlayerAlerts.Count);
        Assert.All(f.CallUp.Entries, e => Assert.NotNull(e.NotifiedAt));
        Assert.Equal(1, f.Saves);
    }

    [Fact]
    public async Task The_meeting_can_be_a_league_ground_with_its_map_or_a_place_written_by_hand()
    {
        var f = new TrainingFixture();

        var dto = await f.SaveCallUp().Handle(new(f.Squad.Id, f.Upcoming.Id, [f.Pelayo.Id], f.Upcoming.KickoffAt.AddHours(-2), f.Pixarra.Id, "Se ignora", null, Publish: true), default);

        Assert.Equal((f.Pixarra.Id, (string?)null), (dto.MeetGround?.Id, dto.MeetPlace));
        Assert.Equal(["Real Titánico"], dto.MeetGround!.HomeTeams);
        // El campo del partido: el que trae el partido («La Florida»), el habitual del equipo de casa.
        Assert.Equal(f.LaFlorida.Id, dto.MatchGround?.Id);
        Assert.Contains("La Pixarra", Assert.Single(f.Alerts, a => a.PlayerId == f.PelayoAccount.Id).Message);

        var unknown = await Assert.ThrowsAsync<NotFoundException>(() =>
            f.SaveCallUp().Handle(new(f.Squad.Id, f.Upcoming.Id, [f.Pelayo.Id], null, Guid.NewGuid(), null, null, Publish: false), default));
        Assert.Equal(ErrorCode.GroundNotFound, unknown.Code);

        var written = await f.SaveCallUp().Handle(new(f.Squad.Id, f.Upcoming.Id, [f.Pelayo.Id], null, null, "Campo de Otero (obras en el nuestro)", null, Publish: false), default);
        Assert.Equal(((Guid?)null, "Campo de Otero (obras en el nuestro)"), (written.MeetGround?.Id, written.MeetPlace));
    }

    [Fact]
    public async Task A_draft_tells_nobody_and_republishing_only_tells_who_changes()
    {
        var f = new TrainingFixture();
        await f.SaveCallUp().Handle(new(f.Squad.Id, f.Upcoming.Id, [f.Pelayo.Id], null, null, null, null, Publish: false), default);
        Assert.Empty(f.Alerts);
        Assert.Equal(CallUpStatus.Draft, f.CallUp.Status);

        await f.SaveCallUp().Handle(new(f.Squad.Id, f.Upcoming.Id, [f.Pelayo.Id], null, null, null, null, Publish: true), default);
        Assert.Equal(2, f.PlayerAlerts.Count);

        // Nel entra en la convocatoria: su aviso anterior («no vas») se resuelve y recibe el nuevo; Pelayo no vuelve a oír nada.
        f.Clock.Advance(TimeSpan.FromMinutes(10));
        await f.SaveCallUp().Handle(new(f.Squad.Id, f.Upcoming.Id, [f.Pelayo.Id, f.Nel.Id], null, null, null, null, Publish: false), default);

        Assert.Equal(3, f.PlayerAlerts.Count);
        var nelAlerts = f.Alerts.Where(a => a.PlayerId == f.NelAccount.Id).OrderBy(a => a.CreatedAt).ToList();
        Assert.Equal([true, false], nelAlerts.Select(a => a.IsResolved));
        Assert.Equal(AlertKind.MatchCallUp, nelAlerts[1].Kind);
        Assert.False(Assert.Single(f.Alerts, a => a.PlayerId == f.PelayoAccount.Id).IsResolved);
    }

    [Fact]
    public async Task Signing_the_call_up_clears_the_player_alert_and_tells_the_staff_nothing()
    {
        var f = new TrainingFixture();
        await f.SaveCallUp().Handle(new(f.Squad.Id, f.Upcoming.Id, [f.Pelayo.Id], null, null, null, null, Publish: true), default);

        var mine = await f.Respond(f.PelayoUser).Handle(new(f.CallUp.Id, CallUpResponse.Confirmed), default);

        Assert.Equal(CallUpResponse.Confirmed, mine.Mine.Response);
        Assert.True(Assert.Single(f.Alerts, a => a.PlayerId == f.PelayoAccount.Id).IsResolved);
        // Los partidos no llevan avisos del jugador: la firma se ve en la convocatoria, la campanita del staff no suena.
        Assert.DoesNotContain(f.Alerts, a => (a.CoachId == f.Coach.Id || a.ClubId == f.Club.Id) && a.Kind != AlertKind.CallUpShort);
        Assert.Equal(2, f.PlayerAlerts.Count);
    }

    [Fact]
    public async Task A_player_outside_the_squad_cannot_answer_and_the_not_called_one_only_acknowledges()
    {
        var f = new TrainingFixture();
        await f.SaveCallUp().Handle(new(f.Squad.Id, f.Upcoming.Id, [f.Pelayo.Id], null, null, null, null, Publish: true), default);

        var stranger = await Assert.ThrowsAsync<ForbiddenException>(() => f.Respond(f.StrangerUser).Handle(new(f.CallUp.Id, CallUpResponse.Confirmed), default));
        var notCalled = await Assert.ThrowsAsync<DomainException>(() => f.Respond(f.NelUser).Handle(new(f.CallUp.Id, CallUpResponse.Confirmed), default));
        var seen = await f.Respond(f.NelUser).Handle(new(f.CallUp.Id, CallUpResponse.Acknowledged), default);

        Assert.Equal(ErrorCode.SquadPrivate, stranger.Code);
        Assert.Equal(ErrorCode.CallUpNotCalled, notCalled.Code);
        Assert.Equal(CallUpResponse.Acknowledged, seen.Mine.Response);
        Assert.True(Assert.Single(f.Alerts, a => a.PlayerId == f.NelAccount.Id).IsResolved);
    }

    [Fact]
    public async Task The_staff_sees_who_got_the_call_up_and_who_opened_it()
    {
        var f = new TrainingFixture();
        var sent = await f.SaveCallUp().Handle(new(f.Squad.Id, f.Upcoming.Id, [f.Pelayo.Id], null, null, null, null, Publish: true), default);

        // Un check: les ha llegado a los dos con cuenta. Xuan no tiene cuenta: no cuenta como enviada.
        Assert.Equal((2, 0), (sent.Counts.Sent, sent.Counts.Seen));
        Assert.Null(sent.Entries.Single(e => e.SquadPlayerId == f.Xuan.Id).SentAt);

        f.Clock.Advance(TimeSpan.FromMinutes(5));
        var opened = await f.MarkSeen(f.NelUser).Handle(new(f.CallUp.Id), default);
        f.Clock.Advance(TimeSpan.FromMinutes(5));
        var again = await f.MarkSeen(f.NelUser).Handle(new(f.CallUp.Id), default);

        // Abrirla otra vez no mueve la hora de la primera; verla no es firmarla.
        Assert.Equal(Now.AddMinutes(5), opened.Mine.SeenAt);
        Assert.Equal(Now.AddMinutes(5), again.Mine.SeenAt);
        Assert.Equal(CallUpResponse.Pending, again.Mine.Response);

        // Firmar sin haberla abierto antes también cuenta como vista.
        await f.Respond(f.PelayoUser).Handle(new(f.CallUp.Id, CallUpResponse.Confirmed), default);
        var staff = await f.Resend().Handle(new(f.Squad.Id, f.Upcoming.Id), default);
        Assert.Equal((2, 2), (staff.Counts.Sent, staff.Counts.Seen));
    }

    [Fact]
    public async Task The_open_call_up_page_learns_from_a_light_stamp_when_someone_signs_or_opens_it()
    {
        var f = new TrainingFixture();
        Task<CallUpStampDto> Stamp(ICurrentUser user) => f.GetCallUpStamp(user).Handle(new(f.Squad.Id, f.Upcoming.Id), default);

        // Sin enviar no hay nada que seguir: el borrador da la misma huella que no tener convocatoria.
        var none = (await Stamp(f.CoachUser)).Stamp;
        var draft = await f.SaveCallUp().Handle(new(f.Squad.Id, f.Upcoming.Id, [f.Pelayo.Id], null, null, null, null, Publish: false), default);
        Assert.Equal(none, draft.Stamp);
        Assert.Equal(none, (await Stamp(f.PelayoUser)).Stamp);

        var sent = await f.SaveCallUp().Handle(new(f.Squad.Id, f.Upcoming.Id, [f.Pelayo.Id], null, null, null, null, Publish: true), default);
        Assert.NotEqual(none, sent.Stamp);
        Assert.Equal(sent.Stamp, (await Stamp(f.NelUser)).Stamp);

        // Nel la abre: el doble check cambia lo que se ve.
        f.Clock.Advance(TimeSpan.FromMinutes(5));
        await f.MarkSeen(f.NelUser).Handle(new(f.CallUp.Id), default);
        var seen = (await Stamp(f.CoachUser)).Stamp;
        Assert.NotEqual(sent.Stamp, seen);

        // Pelayo firma: la huella cambia y es la misma que trae la convocatoria entera.
        await f.Respond(f.PelayoUser).Handle(new(f.CallUp.Id, CallUpResponse.Confirmed), default);
        var signed = await f.GetCallUp(f.CoachUser).Handle(new(f.Squad.Id, f.Upcoming.Id), default);
        Assert.NotEqual(seen, signed.Stamp);
        Assert.Equal(signed.Stamp, (await Stamp(f.PelayoUser)).Stamp);

        // Empieza el partido: cambia una vez más, para que la página la enseñe cerrada.
        f.Clock.Advance(TimeSpan.FromDays(3));
        Assert.NotEqual(signed.Stamp, (await Stamp(f.CoachUser)).Stamp);
        await Assert.ThrowsAsync<ForbiddenException>(() => Stamp(f.StrangerUser));
    }

    [Fact]
    public async Task Resending_only_reaches_who_has_not_opened_it_and_a_draft_cannot_be_seen()
    {
        var f = new TrainingFixture();
        await f.SaveCallUp().Handle(new(f.Squad.Id, f.Upcoming.Id, [f.Pelayo.Id], null, null, null, null, Publish: false), default);

        var draft = await Assert.ThrowsAsync<DomainException>(() => f.MarkSeen(f.PelayoUser).Handle(new(f.CallUp.Id), default));
        var resendDraft = await Assert.ThrowsAsync<DomainException>(() => f.Resend().Handle(new(f.Squad.Id, f.Upcoming.Id), default));
        Assert.Equal(ErrorCode.CallUpNotPublished, draft.Code);
        Assert.Equal(ErrorCode.CallUpNotPublished, resendDraft.Code);

        await f.SaveCallUp().Handle(new(f.Squad.Id, f.Upcoming.Id, [f.Pelayo.Id], null, null, null, null, Publish: true), default);
        await f.MarkSeen(f.PelayoUser).Handle(new(f.CallUp.Id), default);
        f.Clock.Advance(TimeSpan.FromHours(1));

        await f.Resend().Handle(new(f.Squad.Id, f.Upcoming.Id), default);

        // Pelayo ya la vio: no le llega nada. Nel recibe otro aviso y el anterior se da por resuelto.
        Assert.Single(f.Alerts, a => a.PlayerId == f.PelayoAccount.Id);
        var nel = f.Alerts.Where(a => a.PlayerId == f.NelAccount.Id).OrderBy(a => a.CreatedAt).ToList();
        Assert.Equal([true, false], nel.Select(a => a.IsResolved));
        Assert.Equal(AlertKind.MatchNotCalledUp, nel[1].Kind);
        await Assert.ThrowsAsync<ForbiddenException>(() => f.Resend(f.NelUser).Handle(new(f.Squad.Id, f.Upcoming.Id), default));
    }

    [Fact]
    public async Task A_call_up_sent_short_warns_the_staff_and_the_club_until_it_is_complete()
    {
        var f = new TrainingFixture();
        var extra = ExtraPlayers
            .Select(n => f.Squad.AddPlayer(n, Position.Midfielder, null, null, Now).Id).ToList();
        List<Guid> five = [f.Pelayo.Id, f.Nel.Id, f.Xuan.Id, extra[0], extra[1]];

        var sent = await f.SaveCallUp().Handle(new(f.Squad.Id, f.Upcoming.Id, five, null, null, null, null, Publish: true), default);

        Assert.Equal((7, true), (sent.Size, sent.SizeFixed));
        var coach = Assert.Single(f.Alerts, a => a.CoachId == f.Coach.Id);
        var club = Assert.Single(f.Alerts, a => a.ClubId == f.Club.Id);
        Assert.Equal((AlertKind.CallUpShort, AlertKind.CallUpShort), (coach.Kind, club.Kind));
        Assert.StartsWith("Faltan 2 por convocar: CD Vallobín - Real Titánico", coach.Title);
        Assert.Contains("es de 7 y se ha enviado con 5", coach.Message);
        Assert.Equal($"/plantillas/{f.Squad.Id}/partidos/{f.Upcoming.Id}?tab=convocatoria", coach.Link);

        // Guardar sin cambiar cuántos faltan no repite el aviso.
        await f.SaveCallUp().Handle(new(f.Squad.Id, f.Upcoming.Id, five, null, null, "Notas", null, Publish: true), default);
        Assert.Single(f.Alerts, a => a.CoachId == f.Coach.Id);

        // Falta uno: el aviso anterior se resuelve y llega el nuevo.
        await f.SaveCallUp().Handle(new(f.Squad.Id, f.Upcoming.Id, [.. five, extra[2]], null, null, null, null, Publish: true), default);
        var coachAlerts = f.Alerts.Where(a => a.CoachId == f.Coach.Id).OrderBy(a => a.CreatedAt).ToList();
        Assert.Equal([true, false], coachAlerts.Select(a => a.IsResolved));
        Assert.StartsWith("Faltan 1 por convocar", coachAlerts[1].Title);

        // Completa: nada abierto. Y nunca a más del número.
        await f.SaveCallUp().Handle(new(f.Squad.Id, f.Upcoming.Id, [.. five, extra[2], extra[3]], null, null, null, null, Publish: true), default);
        Assert.All(f.Alerts.Where(a => a.Kind == AlertKind.CallUpShort), a => Assert.True(a.IsResolved));
        var over = await Assert.ThrowsAsync<DomainException>(() =>
            f.SaveCallUp().Handle(new(f.Squad.Id, f.Upcoming.Id, [.. five, .. extra.Skip(2)], null, null, null, null, Publish: true), default));
        Assert.Equal(ErrorCode.CallUpOverSize, over.Code);
    }

    [Fact]
    public async Task Without_a_fixed_number_each_call_up_asks_for_its_own_and_proposes_the_last_one()
    {
        var f = new TrainingFixture();
        f.Squad.SetCallUpSize(null);

        var missing = await Assert.ThrowsAsync<DomainException>(() =>
            f.SaveCallUp().Handle(new(f.Squad.Id, f.Upcoming.Id, [f.Pelayo.Id], null, null, null, null, Publish: false), default));
        Assert.Equal(ErrorCode.CallUpSizeRequired, missing.Code);

        var draft = await f.SaveCallUp().Handle(new(f.Squad.Id, f.Upcoming.Id, [f.Pelayo.Id], null, null, null, null, Publish: false, Size: 9), default);
        Assert.Equal((9, false), (draft.Size, draft.SizeFixed));
        // Un borrador corto no avisa a nadie: el aviso es al enviarla.
        Assert.Empty(f.Alerts);

        // Al preguntar en otro partido se propone el número de la última; a los jugadores no se les enseña.
        var next = Match.Schedule(f.Upcoming.SeasonId, 3, f.Team.Id, f.Rival.Id, Now.AddDays(10), "La Florida", null);
        f.ExtraMatches.Add(next);
        var other = await f.GetCallUp(f.CoachUser).Handle(new(f.Squad.Id, next.Id), default);
        Assert.Equal(((int?)null, 9), (other.Size, other.SuggestedSize));
        Assert.Null((await f.GetCallUp(f.PelayoUser).Handle(new(f.Squad.Id, next.Id), default)).SuggestedSize);
    }
}
