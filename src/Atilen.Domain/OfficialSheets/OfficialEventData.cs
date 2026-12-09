namespace Atilen.Domain.OfficialSheets;

public sealed record OfficialEventData(
    MatchSide Side,
    OfficialEventType Type,
    int Minute,
    int? ExtraMinute,
    string PlayerName,
    string? RelatedPlayerName);
