using System.Reflection;

namespace Atilen.Application.Tests.Support;

// Dobles de cualquier interfaz hechos con DispatchProxy: cada llamada pasa por `call` con el nombre del método y sus
// argumentos. Sin `call`, cualquier llamada falla con NotSupportedException (para lo que la prueba no debe tocar).
// El proyecto la importa con «using static», así que en los tests basta con Stub<IAlgo>(...).
internal static class Stubs
{
    public static T Stub<T>(Func<string, object?[]?, object?>? call = null) where T : class
    {
        var stub = DispatchProxy.Create<T, StoreProxy>();
        ((StoreProxy)(object)stub).Call = call ?? ((method, _) => throw new NotSupportedException(method));
        return stub;
    }
}
