using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;

namespace Atilen.Domain.OfficialSheets;

public sealed class OfficialSheetEvent : Entity
{
    public Guid SheetId { get; private set; }
    public int Order { get; private set; }
    public MatchSide Side { get; private set; }
    public OfficialEventType Type { get; private set; }
    public int Minute { get; private set; }
    public int? ExtraMinute { get; private set; }
    public string PlayerName { get; private set; } = string.Empty;

    public string? RelatedPlayerName { get; private set; }

    private OfficialSheetEvent() { }

    internal static OfficialSheetEvent Create(Guid sheetId, OfficialEventData data, int order)
    {
        if (!Enum.IsDefined(data.Type))
            throw new DomainException(ErrorCode.OfficialSheetInvalidEvent);

        return new OfficialSheetEvent
        {
            Id = NewId(),
            SheetId = sheetId,
            Order = order,
            Side = data.Side,
            Type = data.Type,
            Minute = Guard.InRange(data.Minute, 0, 130, "minuto"),
            ExtraMinute = data.ExtraMinute,
            PlayerName = Guard.NotEmpty(data.PlayerName, "jugador", 150),
            RelatedPlayerName = string.IsNullOrWhiteSpace(data.RelatedPlayerName) ? null : data.RelatedPlayerName.Trim(),
        };
    }
}
