using Atilen.Domain.Common;
using Atilen.Domain.Squads;

namespace Atilen.Domain.OfficialSheets;

public static class OfficialStaffRoles
{
    // Las funciones que escribe asturfutbol.es en el «Cuerpo Técnico» del acta: «Entrenador», «2ºEntrenador», «DEL. Equipo»,
    // «DEL. Campo», «Fisioterapeuta», «Encargado Material»... Lo que no se reconoce queda como «Otro» con su texto.
    public static OfficialStaffRole FromLabel(string label)
    {
        var text = NameNormalizer.Normalize(label).Replace("º", " ").Replace("ª", " ").Replace(":", " ").Trim();
        bool Has(string word) => text.Contains(word, StringComparison.Ordinal);

        if (Has("portero")) return OfficialStaffRole.GoalkeeperCoach;
        if (Has("fisic") || Has("prep")) return OfficialStaffRole.FitnessCoach;
        if (Has("entrenador") || Has("tecnico"))
            return text.StartsWith('2') || Has("segundo") || Has("ayudante") || Has("auxiliar") || Has("practicas")
                ? OfficialStaffRole.AssistantCoach
                : OfficialStaffRole.HeadCoach;
        if (Has("del") && Has("campo")) return OfficialStaffRole.FieldDelegate;
        if (Has("delegado") || Has("del equipo") || text.StartsWith("del ", StringComparison.Ordinal)) return OfficialStaffRole.TeamDelegate;
        if (Has("fisio")) return OfficialStaffRole.Physio;
        if (Has("medic") || Has("ats") || Has("due") || Has("enfermer") || Has("sanitari")) return OfficialStaffRole.Medical;
        if (Has("material") || Has("utiller")) return OfficialStaffRole.KitManager;
        return OfficialStaffRole.Other;
    }

    // Cuando un equipo no lleva entrenador, el acta pone «No presenta» en su sitio: no es nadie.
    public static bool NotAPerson(string fullName)
    {
        var name = NameNormalizer.Normalize(fullName.Replace(',', ' '));
        return name.StartsWith("no present", StringComparison.Ordinal) || name is "sin entrenador" or "ninguno" or "no";
    }

    // La función equivalente en el cuerpo técnico de una plantilla de la app.
    public static StaffRole ToStaffRole(this OfficialStaffRole role) => role switch
    {
        OfficialStaffRole.HeadCoach => StaffRole.HeadCoach,
        OfficialStaffRole.AssistantCoach or OfficialStaffRole.GoalkeeperCoach or OfficialStaffRole.FitnessCoach => StaffRole.AssistantCoach,
        OfficialStaffRole.TeamDelegate or OfficialStaffRole.FieldDelegate => StaffRole.Delegate,
        OfficialStaffRole.Physio or OfficialStaffRole.Medical => StaffRole.Physio,
        _ => StaffRole.Other,
    };
}
