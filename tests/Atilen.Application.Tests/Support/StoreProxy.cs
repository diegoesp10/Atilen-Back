using System.Reflection;

namespace Atilen.Application.Tests.Support;

// El proxy de Stubs.Stub: reenvía cada llamada de la interfaz a Call.
public class StoreProxy : DispatchProxy
{
    public Func<string, object?[]?, object?> Call { get; set; } = null!;
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => Call(targetMethod!.Name, args);
}
