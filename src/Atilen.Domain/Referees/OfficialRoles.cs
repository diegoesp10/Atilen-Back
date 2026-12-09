namespace Atilen.Domain.Referees;

public static class OfficialRoles
{
    public static OfficialDuty Duty(this OfficialRole role) => role == OfficialRole.Referee ? OfficialDuty.Main : OfficialDuty.Assistant;
}
