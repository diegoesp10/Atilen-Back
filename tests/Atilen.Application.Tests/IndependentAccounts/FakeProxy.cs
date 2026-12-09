using System.Reflection;

namespace Atilen.Application.Tests.IndependentAccounts;

public class FakeProxy : DispatchProxy
{
    public Dictionary<string, Func<object?[], object?>> Calls { get; } = [];

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        if (Calls.TryGetValue(targetMethod!.Name, out var call)) return call(args ?? []);

        var type = targetMethod.ReturnType;
        if (type == typeof(Task)) return Task.CompletedTask;
        if (!type.IsGenericType || type.GetGenericTypeDefinition() != typeof(Task<>))
            return type.IsValueType && type != typeof(void) ? Activator.CreateInstance(type) : null;

        var inner = type.GetGenericArguments()[0];
        object? value = inner.IsGenericType && inner.GetGenericTypeDefinition() == typeof(IReadOnlyList<>)
            ? Array.CreateInstance(inner.GetGenericArguments()[0], 0)
            : inner.IsGenericType && inner.GetGenericTypeDefinition() == typeof(IReadOnlyDictionary<,>)
                ? Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(inner.GetGenericArguments()))
                : inner.IsValueType ? Activator.CreateInstance(inner) : null;
        return typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(inner).Invoke(null, [value]);
    }
}
