namespace Atilen.Infrastructure.Jobs;

// Ejecución en curso: las llamadas a webs externas hechas dentro de ella quedan apuntadas a su nombre.
internal static class JobContext
{
    private static readonly AsyncLocal<Guid?> Current = new();

    public static Guid? RunId
    {
        get => Current.Value;
        set => Current.Value = value;
    }
}
