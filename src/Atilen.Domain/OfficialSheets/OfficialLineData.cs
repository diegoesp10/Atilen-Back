namespace Atilen.Domain.OfficialSheets;

public sealed record OfficialLineData(
    MatchSide Side,
    int? ShirtNumber,
    string FullName,
    bool Started,
    int? MinuteIn,
    int? MinuteOut,
    int MinutesPlayed,
    int Goals,
    int PenaltyGoals,
    int OwnGoals,
    int YellowCards,
    bool RedCard);
