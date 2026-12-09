using System.ComponentModel;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Licensing;
using Atilen.Application.Moderation;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Matches;
using Atilen.Domain.Referees;
using Atilen.Domain.Squads;
using FluentValidation;

namespace Atilen.Application.Referees;

public sealed record RateRefereeCommand(
    Guid MatchId,
    Guid RefereeId,
    [property: Description("De 0 a 10; null (o sin enviar) si noVote es true.")]
    int? Score,
    [property: Description("Opcional: por qué esa nota (hasta 1000 caracteres).")]
    string? Comment,
    [property: Description("Solo si el club tiene los dos equipos del partido: en nombre de cuál puntúa.")]
    Guid? TeamId = null,
    [property: Description("Tiene que ser true: la nota es definitiva y se confirma antes de guardarla.")]
    bool Confirmed = false,
    [property: Description("true para no votar a este árbitro («No votado»): sin nota ni comentario, y también definitivo.")]
    bool NoVote = false,
    [property: Description("Opcional: hasta 5 jugadas del vídeo del partido de tu equipo que enseñan aciertos o errores; definitivas y públicas como la nota.")]
    IReadOnlyList<RefereeClipRequest>? Clips = null) : ICommand<MatchOfficialsDto>;

internal sealed class RateRefereeValidator : AbstractValidator<RateRefereeCommand>
{
    public RateRefereeValidator(CommentModeration moderation)
    {
        RuleFor(x => x.MatchId).NotEmpty();
        RuleFor(x => x.RefereeId).NotEmpty();
        RuleFor(x => x.Score).NotNull().InclusiveBetween(0, RefereeRating.MaxScore).WithName("Nota").When(x => !x.NoVote);
        RuleFor(x => x.Score).Null().WithName("Nota").When(x => x.NoVote);
        RuleFor(x => x.Comment).Empty().WithCatalogMessage(ErrorCode.RefereeNoVoteComment).When(x => x.NoVote);
        RuleFor(x => x.Comment).MaximumLength(RefereeRating.MaxCommentLength).WithName("Comentario");
        // Sin palabrotas, insultos, vejaciones ni amenazas (tabla PalabrasProhibidas): el comentario es público y definitivo.
        RuleFor(x => x.Comment).CustomAsync(async (comment, context, cancellationToken) =>
        {
            var found = await moderation.FindAsync(comment, cancellationToken);
            if (found.Count > 0) context.AddFailure(CommentModeration.Failure(nameof(RateRefereeCommand.Comment), found));
        });
        RuleFor(x => x.Confirmed).Equal(true).WithCatalogMessage(ErrorCode.RefereeRatingNotConfirmed);
        RuleFor(x => x.Clips).Empty().WithCatalogMessage(ErrorCode.RefereeNoVoteClips).When(x => x.NoVote);
        RuleFor(x => x.Clips).Must(c => c is null || c.Count <= RefereeRating.MaxClips)
            .WithCatalogMessage(ErrorCode.RefereeTooManyClips, RefereeRating.MaxClips);
        RuleForEach(x => x.Clips).SetValidator(new RefereeClipRequestValidator(moderation));
    }
}

internal sealed class RateRefereeHandler(
    ICurrentUser currentUser,
    ILicenseGate licenses,
    IMatchStore matches,
    IClubStore clubs,
    ISquadStore squads,
    ICoachStore coaches,
    IRefereeStore referees,
    RefereeClipAttacher clipAttacher,
    MatchOfficialsBuilder builder,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<RateRefereeCommand, MatchOfficialsDto>
{
    public async Task<MatchOfficialsDto> Handle(RateRefereeCommand command, CancellationToken cancellationToken)
    {
        await RefereeAccess.EnsureRaterAsync(currentUser, licenses, cancellationToken);
        var match = await matches.GetByIdAsync(command.MatchId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.MatchNotFound, command.MatchId);
        var now = clock.GetUtcNow();
        if (!match.IsOver(now)) throw new ConflictException(ErrorCode.RefereeMatchNotOver);

        var teamId = await RefereeAccess.RaterTeamAsync(match, currentUser, clubs, squads, clock, command.TeamId, cancellationToken)
            ?? throw new ForbiddenException(ErrorCode.RefereeTeamNotInMatch);
        var official = (await referees.GetOfficialsAsync(match.Id, cancellationToken)).FirstOrDefault(o => o.RefereeId == command.RefereeId)
            ?? throw new NotFoundException(ErrorCode.RefereeNotInMatch);

        // Las notas son definitivas: si el equipo ya puntuó a este árbitro (su club o cualquiera de sus técnicos), no hay otra.
        var rated = (await referees.GetRatingsByMatchesAsync([match.Id], cancellationToken))
            .Any(r => r.TeamId == teamId && r.RefereeId == official.RefereeId);
        if (rated)
            throw new ConflictException(ErrorCode.RefereeAlreadyRated, (await referees.GetByIdAsync(official.RefereeId, cancellationToken))?.Name ?? "este árbitro");

        var rater = await RefereeAccess.RaterAsync(match, teamId, currentUser, clubs, coaches, squads, clock, cancellationToken);
        // Los recortes los prepara después el servicio de vídeo (mira la cola cada Highlights:PollSeconds); la nota ya los lleva.
        var clips = command.NoVote ? [] : await clipAttacher.PrepareAsync(match, teamId, command.Clips ?? [], cancellationToken);
        referees.AddRating(RefereeRating.Rate(
            official, teamId, command.NoVote ? null : command.Score, command.NoVote ? null : command.Comment, rater, now, clips));
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return await builder.BuildAsync(match, teamId, cancellationToken);
    }
}
