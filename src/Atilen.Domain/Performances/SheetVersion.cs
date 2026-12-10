namespace Atilen.Domain.Performances;

// La versión de una línea del acta o de los datos del equipo tal como la ve quien la edita: la lee con el acta y la
// devuelve al guardar, y si ya no es la misma es que otro ha guardado mientras tanto. Lleva el Id además de la revisión
// porque una línea que se borra y se vuelve a crear empieza otra vez por la 1. «0»: aún no hay nada guardado.
public static class SheetVersion
{
    public const string None = "0";

    public static string Of(PlayerMatchPerformance? line) => line is null ? None : $"{line.Id:N}.{line.Revision}";

    public static string Of(TeamMatchStats? stats) => stats is null ? None : $"{stats.Id:N}.{stats.Revision}";
}
