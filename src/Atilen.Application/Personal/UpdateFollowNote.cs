using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Licensing;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Follows;
using FluentValidation;

namespace Atilen.Application.Personal;

public sealed record UpdateFollowNoteCommand(Guid FollowId, string? Note) : ICommand<FollowDto>;

internal sealed class UpdateFollowNoteValidator : AbstractValidator<UpdateFollowNoteCommand>
{
    public UpdateFollowNoteValidator()
    {
        RuleFor(x => x.FollowId).NotEmpty();
        RuleFor(x => x.Note).MaximumLength(Follow.MaxNoteLength).WithCatalogMessage(ErrorCode.FollowNoteTooLong, Follow.MaxNoteLength);
    }
}

internal sealed class UpdateFollowNoteHandler(
    ICurrentUser currentUser,
    ILicenseGate gate,
    IFollowStore follows,
    FollowCards cards,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<UpdateFollowNoteCommand, FollowDto>
{
    public async Task<FollowDto> Handle(UpdateFollowNoteCommand command, CancellationToken cancellationToken)
    {
        var owner = await PersonalAccess.FollowerAsync(currentUser, gate, cancellationToken);
        var follow = await Follows.MineAsync(follows, owner, command.FollowId, cancellationToken);
        follow.SetNote(command.Note, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return (await cards.BuildAsync([follow], cancellationToken))[0];
    }
}
