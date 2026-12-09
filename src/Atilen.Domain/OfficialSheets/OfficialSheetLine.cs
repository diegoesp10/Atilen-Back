using Atilen.Domain.Common;

namespace Atilen.Domain.OfficialSheets;

public sealed class OfficialSheetLine : Entity
{
    public Guid SheetId { get; private set; }
    public MatchSide Side { get; private set; }
    public int? ShirtNumber { get; private set; }
    public string FullName { get; private set; } = string.Empty;
    public string NormalizedName { get; private set; } = string.Empty;
    public bool Started { get; private set; }

    public int? MinuteIn { get; private set; }

    public int? MinuteOut { get; private set; }

    public int MinutesPlayed { get; private set; }
    public int Goals { get; private set; }
    public int PenaltyGoals { get; private set; }
    public int OwnGoals { get; private set; }
    public int YellowCards { get; private set; }
    public bool RedCard { get; private set; }

    public bool Played => MinuteIn is not null;

    private OfficialSheetLine() { }

    internal static OfficialSheetLine Create(Guid sheetId, OfficialLineData data)
    {
        var name = Guard.NotEmpty(data.FullName, "jugador", 150);

        return new OfficialSheetLine
        {
            Id = NewId(),
            SheetId = sheetId,
            Side = data.Side,
            ShirtNumber = data.ShirtNumber is > 0 and < 100 ? data.ShirtNumber : null,
            FullName = name,
            NormalizedName = NameNormalizer.Normalize(name.Replace(',', ' ')),
            Started = data.Started,
            MinuteIn = data.MinuteIn,
            MinuteOut = data.MinuteOut,
            MinutesPlayed = Guard.NotNegative(data.MinutesPlayed, "minutos"),
            Goals = Guard.NotNegative(data.Goals, "goles"),
            PenaltyGoals = Guard.NotNegative(data.PenaltyGoals, "goles de penalti"),
            OwnGoals = Guard.NotNegative(data.OwnGoals, "goles en propia puerta"),
            YellowCards = Guard.InRange(data.YellowCards, 0, 2, "amarillas"),
            RedCard = data.RedCard,
        };
    }
}
