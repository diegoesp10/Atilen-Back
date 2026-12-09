using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Squads;

namespace Atilen.Domain.Referees;

// Nota de un equipo a un miembro del equipo arbitral en un partido que ha jugado: de 0 a 10, con un comentario opcional
// que la explique. La pone el club del equipo o su cuerpo técnico vigente; una por equipo, árbitro y partido, y es
// definitiva: no se cambia ni se borra. Es pública, con quién la puso, para que se vea el porqué de cada nota.
// El equipo también puede no votar: Score queda en null («No votado»), sin comentario, pero con quién lo decidió. Cuenta
// como contestado (deja de estar pendiente) y no entra en las medias.
// Con la nota pueden ir jugadas del vídeo del partido que enseñan aciertos o errores (RefereeRatingClip): definitivas y
// públicas como la nota; el «No votado» va sin ellas.
public sealed class RefereeRating : AggregateRoot
{
    public const int MaxScore = 10;
    public const int MaxCommentLength = 1000;
    public const int MaxRaterNameLength = 150;
    public const int MaxClips = 5;

    private readonly List<RefereeRatingClip> _clips = [];

    public Guid MatchId { get; private set; }
    public Guid RefereeId { get; private set; }
    public OfficialRole Role { get; private set; }
    public Guid TeamId { get; private set; }
    public int? Score { get; private set; }
    public string? Comment { get; private set; }
    public Guid? RatedByClubId { get; private set; }
    public Guid? RatedByCoachId { get; private set; }
    public Guid? RatedByUserId { get; private set; }
    public string RaterName { get; private set; } = string.Empty;
    public StaffRole? RaterStaffRole { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    // El administrador puede retirar un comentario fuera de lugar: la nota sigue y el texto se guarda, pero no se publica.
    public DateTimeOffset? CommentHiddenAt { get; private set; }
    public Guid? CommentHiddenByUserId { get; private set; }

    public IReadOnlyCollection<RefereeRatingClip> Clips => _clips.AsReadOnly();

    public bool NoVote => Score is null;
    public bool CommentHidden => CommentHiddenAt is not null;
    public string? PublicComment => CommentHidden ? null : Comment;

    // Cuántas jugadas caben todavía: las retiradas por la administración siguen contando; el «No votado» no lleva ninguna.
    public int ClipsLeft => NoVote ? 0 : MaxClips - _clips.Count;

    private RefereeRating() { }

    public static RefereeRating Rate(
        MatchOfficial official, Guid teamId, int? score, string? comment, RefereeRater rater, DateTimeOffset now, IReadOnlyList<RefereeClipData>? clips = null)
    {
        clips ??= [];
        if (score is < 0 or > MaxScore) throw new DomainException(ErrorCode.RefereeScoreRange, MaxScore);
        if (score is null && !string.IsNullOrWhiteSpace(comment)) throw new DomainException(ErrorCode.RefereeNoVoteComment);
        if (score is null && clips.Count > 0) throw new DomainException(ErrorCode.RefereeNoVoteClips);
        if (clips.Count > MaxClips) throw new DomainException(ErrorCode.RefereeTooManyClips, MaxClips);
        if (clips.DistinctBy(c => c.ClipId).Count() != clips.Count) throw new DomainException(ErrorCode.RefereeClipRepeated);
        if (rater.ClubId is null == rater.CoachId is null) throw new DomainException(ErrorCode.RefereeRaterRequired);

        var rating = new RefereeRating
        {
            Id = NewId(),
            MatchId = official.MatchId,
            RefereeId = official.RefereeId,
            Role = official.Role,
            TeamId = Guard.NotEmpty(teamId, nameof(teamId)),
            Score = score,
            Comment = string.IsNullOrWhiteSpace(comment) ? null : Guard.NotEmpty(comment, "comentario", MaxCommentLength),
            RatedByClubId = rater.ClubId,
            RatedByCoachId = rater.CoachId,
            RatedByUserId = rater.UserId,
            RaterName = Guard.NotEmpty(rater.Name, "quién puntúa", MaxRaterNameLength),
            RaterStaffRole = rater.CoachId is null ? null : rater.StaffRole,
            CreatedAt = now,
            UpdatedAt = now,
        };
        rating._clips.AddRange(clips.Select(RefereeRatingClip.From));
        return rating;
    }

    // Quien puso la nota le añade jugadas después (el vídeo del partido suele subirse días más tarde): se suman a las que
    // llevaba, sin pasar de MaxClips, y son tan definitivas y públicas como ella. La nota y su comentario no cambian.
    public void AttachClips(IReadOnlyList<RefereeClipData> clips, DateTimeOffset now)
    {
        if (clips.Count == 0) return;
        if (NoVote) throw new DomainException(ErrorCode.RefereeNoVoteClips);
        if (clips.Count > ClipsLeft) throw new DomainException(ErrorCode.RefereeClipsNoRoom, _clips.Count, MaxClips);
        if (clips.Select(c => c.ClipId).Concat(_clips.Select(c => c.ClipId)).Distinct().Count() != clips.Count + _clips.Count)
            throw new DomainException(ErrorCode.RefereeClipRepeated);

        var next = _clips.Count == 0 ? 0 : _clips.Max(c => c.Position) + 1;
        _clips.AddRange(clips.Select((clip, i) => RefereeRatingClip.From(clip, next + i)));
        UpdatedAt = now;
    }

    // Si la cuenta que pide es la que puso la nota: el club que la firmó o el mismo técnico.
    public bool IsBy(Guid? clubId, Guid? coachId) =>
        RatedByClubId is { } club ? club == clubId : RatedByCoachId is { } coach && coach == coachId;

    // La administración retira una jugada fuera de lugar (o la vuelve a publicar): la nota y las demás jugadas siguen.
    public void HideClip(Guid ratingClipId, Guid? adminUserId, DateTimeOffset now) => ClipOf(ratingClipId).Hide(adminUserId, now);

    public void ShowClip(Guid ratingClipId) => ClipOf(ratingClipId).Show();

    private RefereeRatingClip ClipOf(Guid ratingClipId) =>
        _clips.FirstOrDefault(c => c.Id == ratingClipId) ?? throw new DomainException(ErrorCode.RefereeClipNotFound, ratingClipId);

    public void HideComment(Guid? adminUserId, DateTimeOffset now)
    {
        if (Comment is null) throw new DomainException(ErrorCode.RefereeRatingNoComment);
        CommentHiddenAt ??= now;
        CommentHiddenByUserId = adminUserId;
    }

    public void ShowComment()
    {
        CommentHiddenAt = null;
        CommentHiddenByUserId = null;
    }
}
