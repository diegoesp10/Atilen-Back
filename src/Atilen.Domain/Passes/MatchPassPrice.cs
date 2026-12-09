using Atilen.Domain.Common;

namespace Atilen.Domain.Passes;

// Precio que el club pone a un partido concreto; lo que quede vacío toma el precio general de su perfil.
public sealed class MatchPassPrice : AggregateRoot
{
    public Guid ClubId { get; private set; }
    public Guid SquadId { get; private set; }
    public Guid MatchId { get; private set; }
    public int? SheetPriceCents { get; private set; }
    public int? VideoPriceCents { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public bool IsEmpty => SheetPriceCents is null && VideoPriceCents is null;

    private MatchPassPrice() { }

    public static MatchPassPrice Create(Guid clubId, Guid squadId, Guid matchId, DateTimeOffset now) =>
        new()
        {
            Id = NewId(),
            ClubId = Guard.NotEmpty(clubId, nameof(clubId)),
            SquadId = Guard.NotEmpty(squadId, nameof(squadId)),
            MatchId = Guard.NotEmpty(matchId, nameof(matchId)),
            UpdatedAt = now,
        };

    public void Set(int? sheetPriceCents, int? videoPriceCents, DateTimeOffset now)
    {
        SheetPriceCents = sheetPriceCents is { } sheet ? Guard.InRange(sheet, 0, MatchPass.MaxPriceCents, "precio del acta") : null;
        VideoPriceCents = videoPriceCents is { } video ? Guard.InRange(video, 0, MatchPass.MaxPriceCents, "precio del vídeo") : null;
        UpdatedAt = now;
    }
}
