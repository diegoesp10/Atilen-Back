using Atilen.Domain.Common;

namespace Atilen.Domain.OfficialSheets;

public sealed class OfficialMatchSheet : AggregateRoot
{
    private readonly List<OfficialSheetLine> _lines = [];
    private readonly List<OfficialSheetEvent> _events = [];
    private readonly List<OfficialSheetStaff> _staff = [];

    public Guid MatchId { get; private set; }
    public string Provider { get; private set; } = string.Empty;

    public string ExternalId { get; private set; } = string.Empty;

    public OfficialSheetStatus Status { get; private set; }
    public string? SourceUrl { get; private set; }
    public string? Referee { get; private set; }
    public string HomeTeamName { get; private set; } = string.Empty;
    public string AwayTeamName { get; private set; } = string.Empty;
    public int? HomeGoals { get; private set; }
    public int? AwayGoals { get; private set; }

    public DateTimeOffset CheckedAt { get; private set; }

    public DateTimeOffset? FetchedAt { get; private set; }

    public IReadOnlyCollection<OfficialSheetLine> Lines => _lines.AsReadOnly();
    public IReadOnlyCollection<OfficialSheetEvent> Events => _events.AsReadOnly();

    // Cuerpo técnico de cada equipo tal como figura en el acta (entrenador, segundo, delegados, fisio, material...).
    public IReadOnlyCollection<OfficialSheetStaff> Staff => _staff.AsReadOnly();

    // Cuándo se leyó el cuerpo técnico del acta (aunque no trajera a nadie); null en las guardadas antes de leerlo.
    public DateTimeOffset? StaffReadAt { get; private set; }

    public bool IsAvailable => Status == OfficialSheetStatus.Available;

    public bool IsProvisional => Status == OfficialSheetStatus.Provisional;

    public bool HasLineups => _lines.Count > 0;

    private OfficialMatchSheet() { }

    public static OfficialMatchSheet Create(Guid matchId, string provider, string externalId, string? sourceUrl, DateTimeOffset now) =>
        new()
        {
            Id = NewId(),
            MatchId = Guard.NotEmpty(matchId, nameof(matchId)),
            Provider = Guard.NotEmpty(provider, nameof(provider), 50),
            ExternalId = Guard.NotEmpty(externalId, nameof(externalId), 200),
            SourceUrl = sourceUrl,
            Status = OfficialSheetStatus.Pending,
            CheckedAt = now,
        };

    public void MarkChecked(DateTimeOffset now) => CheckedAt = now;

    // El acta pública puede venir de otra fuente (otra web) si en la anterior no está o sigue pendiente.
    public void LinkSource(string provider, string externalId, string? sourceUrl)
    {
        Provider = Guard.NotEmpty(provider, nameof(provider), 50);
        ExternalId = Guard.NotEmpty(externalId, nameof(externalId), 200);
        SourceUrl = sourceUrl;
    }

    // closed = false: la web ya publica las alineaciones, pero el árbitro aún no ha cerrado el acta (faltan goles, cambios
    // o tarjetas). Se guarda como provisional, sin marcador, y no cuenta para minutos ni estadísticas.
    public void Apply(OfficialSheetData data, DateTimeOffset now, bool closed = true)
    {
        Referee = data.Referee;
        HomeTeamName = Guard.NotEmpty(data.HomeTeamName, "equipo local", 150);
        AwayTeamName = Guard.NotEmpty(data.AwayTeamName, "equipo visitante", 150);
        HomeGoals = closed ? data.HomeGoals : null;
        AwayGoals = closed ? data.AwayGoals : null;

        _lines.Clear();
        _events.Clear();

        foreach (var line in data.Lines)
            _lines.Add(OfficialSheetLine.Create(Id, line));

        var order = 0;
        foreach (var item in data.Events)
            _events.Add(OfficialSheetEvent.Create(Id, item, order++));

        if (data.Staff is { } staff) ApplyStaff(staff, now);

        Status = _lines.Count == 0 ? OfficialSheetStatus.Pending
            : closed ? OfficialSheetStatus.Available
            : OfficialSheetStatus.Provisional;
        CheckedAt = now;
        if (_lines.Count > 0)
            FetchedAt = now;
    }

    public IEnumerable<OfficialSheetLine> LinesOf(MatchSide side) => _lines.Where(l => l.Side == side);

    // Solo el cuerpo técnico: para las actas guardadas antes de leerlo, releyendo la página ya descargada.
    public void ApplyStaff(IReadOnlyList<OfficialStaffData> staff, DateTimeOffset now)
    {
        _staff.Clear();
        var order = 0;
        foreach (var member in staff)
        {
            if (string.IsNullOrWhiteSpace(member.FullName) || OfficialStaffRoles.NotAPerson(member.FullName)) continue;
            _staff.Add(OfficialSheetStaff.Create(Id, member, order++));
        }
        StaffReadAt = now;
    }

    // La página ya no está guardada: se deja el cuerpo técnico que había y se da por leído.
    public void MarkStaffRead(DateTimeOffset now) => StaffReadAt = now;

    public IEnumerable<OfficialSheetStaff> StaffOf(MatchSide side) => _staff.Where(s => s.Side == side).OrderBy(s => s.Order);
}
