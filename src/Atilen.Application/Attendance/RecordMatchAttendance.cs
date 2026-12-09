using System.ComponentModel;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Licensing;
using Atilen.Domain.Attendance;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Teams;
using FluentValidation;

namespace Atilen.Application.Attendance;

[Description("Una línea al apuntar a mano: con el id de una que ya estaba se conserva (y sus toques de la puerta); sin él, es nueva.")]
public sealed record TicketSaleInput(Guid? Id, string Name, int PriceCents, int Sold);

public sealed record RecordMatchAttendanceCommand(Guid MatchId, int FreeEntries, IReadOnlyList<TicketSaleInput>? Tickets, string? Notes, string? Stamp)
    : ICommand<MatchAttendanceDto>;

internal sealed class RecordMatchAttendanceValidator : AbstractValidator<RecordMatchAttendanceCommand>
{
    public RecordMatchAttendanceValidator()
    {
        RuleFor(x => x.MatchId).NotEmpty();
        RuleFor(x => x.FreeEntries).InclusiveBetween(0, MatchAttendance.MaxPeople);
        RuleFor(x => x.Notes).MaximumLength(MatchAttendance.MaxNotesLength);
        RuleFor(x => x.Tickets!.Count).LessThanOrEqualTo(MatchAttendance.MaxTicketTypes).When(x => x.Tickets is not null).OverridePropertyName("tickets");
        RuleForEach(x => x.Tickets).ChildRules(ticket =>
        {
            ticket.RuleFor(t => t.Name).NotEmpty().MaximumLength(MatchAttendance.MaxTicketNameLength);
            ticket.RuleFor(t => t.PriceCents).InclusiveBetween(0, MatchAttendance.MaxPriceCents);
            ticket.RuleFor(t => t.Sold).InclusiveBetween(0, MatchAttendance.MaxTicketsPerType);
        });
    }
}

// Apuntar o corregir a mano: las cifras quedan como se escriben. Los toques que llevaba de la puerta ya estaban sumados en
// lo que se corrige, así que pasan a formar parte de ellas y se borran. Si mientras se corregía entró más gente (o se
// corrigió en otro sitio), la huella ya no coincide y se avisa en vez de pisarlo.
internal sealed class RecordMatchAttendanceHandler(
    ICurrentUser currentUser,
    IClubStore clubs,
    ILicenseGate licenses,
    ITeamStore teams,
    HomeFixtures fixtures,
    IMatchAttendanceStore attendances,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<RecordMatchAttendanceCommand, MatchAttendanceDto>
{
    public async Task<MatchAttendanceDto> Handle(RecordMatchAttendanceCommand command, CancellationToken cancellationToken)
    {
        var club = await ClubAttendance.LicensedClubAsync(currentUser, clubs, licenses, clock, cancellationToken);
        var (match, teamId) = await fixtures.OfClubAsync(club, command.MatchId, cancellationToken);
        var now = clock.GetUtcNow();
        if (!MatchAttendance.RecordsFor(match.KickoffAt, match.Status, now))
            throw new ConflictException(ErrorCode.AttendanceMatchNotStarted);

        var attendance = await attendances.GetAsync(club.Id, match.Id, cancellationToken);
        if (attendance?.IsOpen == true)
            throw new ConflictException(ErrorCode.AttendanceBoxOfficeOpen);
        var entries = attendance is null ? [] : await attendances.GetAllEntriesAsync(attendance.Id, cancellationToken);
        if (command.Stamp is { } stamp && stamp != ClubAttendance.StampOf(attendance, AttendanceEntryStamp.Of(entries)))
            throw new ConflictException(ErrorCode.AttendanceChanged);

        var isNew = attendance is null;
        attendance ??= match.NewAttendance(club.Id, teamId, now);
        attendance.Record(
            command.FreeEntries,
            (command.Tickets ?? []).Select(t => new TicketSaleDraft(t.Name, t.PriceCents, t.Sold, t.Id)).ToList(),
            command.Notes,
            now);
        if (isNew) attendances.Add(attendance);
        attendances.RemoveEntries(entries);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return await ClubAttendance.RowAsync(match, attendance.TeamId, attendance, attendances, teams, clock, cancellationToken);
    }
}
