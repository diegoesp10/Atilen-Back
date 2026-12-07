using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;

namespace Atilen.Domain.Referees;

// Lo que enseña la jugada: que el árbitro acertó o que se equivocó.
public enum RefereeCallVerdict
{
    Right = 1,
    Wrong = 2,
}

// La decisión arbitral de la jugada.
public enum RefereeCallKind
{
    Foul = 1,
    Penalty = 2,
    Offside = 3,
    Card = 4,
    Goal = 5,
    Handball = 6,
    Other = 7,
}

// Una jugada que el equipo adjunta a su nota, ya con su recorte: el tramo del vídeo (HighlightClip) y lo que cuenta de él.
public sealed record RefereeClipData(Guid ClipId, RefereeCallVerdict Verdict, RefereeCallKind Call, int? Minute, string? Note);

// Una jugada del vídeo del partido adjunta a la nota de un equipo para enseñar un acierto o un error del equipo arbitral:
// el recorte (el mismo archivo que las jugadas destacadas, HighlightClip), si acertó o se equivocó, en qué decisión, el
// minuto del partido y una explicación corta. Es parte de la nota: se guarda con ella, es pública como ella y definitiva.
// La administración puede retirarla si no respeta las normas: se conserva, pero ya no se enseña.
public sealed class RefereeRatingClip : Entity
{
    public const int MaxNoteLength = 280;
    public const int MaxMinute = 150;

    public Guid ClipId { get; private set; }
    public int Position { get; private set; }
    public RefereeCallVerdict Verdict { get; private set; }
    public RefereeCallKind Call { get; private set; }
    public int? Minute { get; private set; }
    public string? Note { get; private set; }
    public DateTimeOffset? HiddenAt { get; private set; }
    public Guid? HiddenByUserId { get; private set; }

    public bool Hidden => HiddenAt is not null;

    private RefereeRatingClip() { }

    internal static RefereeRatingClip From(RefereeClipData data, int position)
    {
        if (!Enum.IsDefined(data.Verdict) || !Enum.IsDefined(data.Call))
            throw new DomainException(ErrorCode.RefereeClipCallInvalid);

        if (data.Minute is < 0 or > MaxMinute)
            throw new DomainException(ErrorCode.RefereeClipMinuteRange, MaxMinute);

        return new RefereeRatingClip
        {
            Id = NewId(),
            ClipId = Guard.NotEmpty(data.ClipId, nameof(data.ClipId)),
            Position = position,
            Verdict = data.Verdict,
            Call = data.Call,
            Minute = data.Minute,
            Note = string.IsNullOrWhiteSpace(data.Note) ? null : Guard.NotEmpty(data.Note, "explicación de la jugada", MaxNoteLength),
        };
    }

    internal void Hide(Guid? adminUserId, DateTimeOffset now)
    {
        HiddenAt ??= now;
        HiddenByUserId = adminUserId;
    }

    internal void Show()
    {
        HiddenAt = null;
        HiddenByUserId = null;
    }
}
