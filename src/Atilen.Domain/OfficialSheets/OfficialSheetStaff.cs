using Atilen.Domain.Common;

namespace Atilen.Domain.OfficialSheets;

public sealed class OfficialSheetStaff : Entity
{
    public Guid SheetId { get; private set; }
    public int Order { get; private set; }
    public MatchSide Side { get; private set; }
    public OfficialStaffRole Role { get; private set; }

    // La función tal como la escribe la federación.
    public string RoleLabel { get; private set; } = string.Empty;
    public string FullName { get; private set; } = string.Empty;
    public string NormalizedName { get; private set; } = string.Empty;

    // Sus tarjetas en el partido (0 a 2 amarillas; con dos, también la roja). Quien figura en dos funciones las lleva en
    // la primera.
    public int YellowCards { get; private set; }
    public bool RedCard { get; private set; }

    private OfficialSheetStaff() { }

    internal static OfficialSheetStaff Create(Guid sheetId, OfficialStaffData data, int order)
    {
        var name = Guard.NotEmpty(data.FullName, "miembro del cuerpo técnico", 150);
        var label = string.IsNullOrWhiteSpace(data.Role) ? "Cuerpo técnico" : data.Role.Trim().TrimEnd(':').Trim();

        return new OfficialSheetStaff
        {
            Id = NewId(),
            SheetId = sheetId,
            Order = order,
            Side = data.Side,
            Role = OfficialStaffRoles.FromLabel(label),
            RoleLabel = label.Length > 60 ? label[..60] : label,
            FullName = name,
            NormalizedName = NameNormalizer.Normalize(name.Replace(',', ' ')),
            YellowCards = Math.Clamp(data.YellowCards, 0, 2),
            RedCard = data.RedCard || data.YellowCards >= 2,
        };
    }
}
