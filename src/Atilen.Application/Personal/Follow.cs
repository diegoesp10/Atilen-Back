using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Licensing;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Follows;
using Atilen.Domain.Teams;
using FluentValidation;

namespace Atilen.Application.Personal;

public sealed record FollowCommand(FollowKind Kind, Guid? TeamId, Guid? RosterEntryId, string? Note) : ICommand<FollowDto>;

internal sealed class FollowValidator : AbstractValidator<FollowCommand>
{
    public FollowValidator()
    {
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.TeamId).NotEmpty().When(x => x.Kind == FollowKind.Team);
        RuleFor(x => x.RosterEntryId).NotEmpty().When(x => x.Kind == FollowKind.Player);
        RuleFor(x => x.Note).MaximumLength(Follow.MaxNoteLength).WithCatalogMessage(ErrorCode.FollowNoteTooLong, Follow.MaxNoteLength);
    }
}

internal sealed class FollowHandler(
    ICurrentUser currentUser,
    ILicenseGate gate,
    IFollowStore follows,
    ITeamStore teams,
    FollowCards cards,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<FollowCommand, FollowDto>
{
    public async Task<FollowDto> Handle(FollowCommand command, CancellationToken cancellationToken)
    {
        var owner = await PersonalAccess.FollowerAsync(currentUser, gate, cancellationToken);
        var mine = await follows.GetByOwnerAsync(owner, cancellationToken);
        var now = clock.GetUtcNow();

        Follow follow;
        if (command.Kind == FollowKind.Team)
        {
            var teamId = command.TeamId!.Value;
            if (await teams.GetByIdAsync(teamId, cancellationToken) is null)
                throw new NotFoundException(ErrorCode.TeamNotFound, teamId);
            // Si ya lo seguía, se queda como estaba (con su nota).
            if (mine.FirstOrDefault(f => f.Targets(FollowKind.Team, teamId, null)) is { } existing)
                return (await cards.BuildAsync([existing], cancellationToken))[0];
            EnsureRoom(mine);
            follow = Follow.Team(owner, teamId, command.Note, now);
        }
        else
        {
            var entryId = command.RosterEntryId!.Value;
            // Una ficha que su club ha retirado de la plantilla publicada es como si no existiera.
            var entry = await teams.GetRosterEntryAsync(entryId, cancellationToken);
            if (entry is null || entry.Hidden)
                throw new NotFoundException(ErrorCode.RosterEntryNotFound, entryId);
            if (mine.FirstOrDefault(f => f.Targets(FollowKind.Player, entry.TeamId, entry.Id)) is { } existing)
                return (await cards.BuildAsync([existing], cancellationToken))[0];
            EnsureRoom(mine);
            follow = Follow.Player(owner, entry, command.Note, now);
        }

        follows.Add(follow);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return (await cards.BuildAsync([follow], cancellationToken))[0];
    }

    private static void EnsureRoom(IReadOnlyList<Follow> mine)
    {
        if (mine.Count >= Follow.MaxPerAccount)
            throw new ConflictException(ErrorCode.FollowLimit, Follow.MaxPerAccount);
    }
}
