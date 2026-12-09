using System.Reflection;
using Atilen.Application.Abstractions.Videos;
using Atilen.Repository.Referees;

namespace Atilen.Application.Tests;

// La API no tiene la clave de R2 y nunca crea el almacén de vídeo: si un repositorio que usa la pidiera, aunque fuera a
// través de un manejador o un servicio, sus rutas darían un 500 al resolverlo (pasó con el vídeo de las jugadas adjuntas a
// las notas a los árbitros, que estaba en IRefereesRepository). Se sigue lo que pide cada constructor hasta IVideoStorage.
public class VideoStorageBoundaryTests
{
    // Los únicos que usa el servicio de vídeo, el proceso que sí tiene el almacén; los demás los usa la API.
    private static readonly string[] VideoServiceRepositories =
        ["HighlightsRepository", "RefereeClipMediaRepository", "VideoAdminRepository", "VideosRepository"];

    private static readonly Assembly[] Ours =
        [typeof(IRefereeClipMediaRepository).Assembly, typeof(IVideoStorage).Assembly, typeof(Atilen.Infrastructure.DependencyInjection).Assembly];

    private static readonly Type[] Concrete = Ours
        .SelectMany(a => a.GetTypes())
        .Where(t => t is { IsClass: true, IsAbstract: false, ContainsGenericParameters: false })
        .ToArray();

    [Fact]
    public void Only_the_video_service_repositories_need_the_storage()
    {
        var repositories = Concrete.Where(t => t.Assembly == typeof(IRefereeClipMediaRepository).Assembly && t.Name.EndsWith("Repository", StringComparison.Ordinal));

        var needStorage = repositories.Where(t => NeedsStorage(t, [])).Select(t => t.Name).Order().ToArray();

        Assert.Contains("RefereeClipMediaRepository", needStorage);
        Assert.Empty(needStorage.Except(VideoServiceRepositories));
    }

    private static bool NeedsStorage(Type type, HashSet<Type> seen)
    {
        if (type == typeof(IVideoStorage)) return true;
        if (!seen.Add(type)) return false;
        return Dependencies(type).Any(dependency => NeedsStorage(dependency, seen));
    }

    // Lo que pide su constructor más largo (el principal); de una abstracción, lo que pide cualquiera de las nuestras que
    // la implementan (un manejador de mensajes, un almacén…). Lo del marco (opciones, registros, el reloj) no se sigue.
    private static IEnumerable<Type> Dependencies(Type type) =>
        (type.IsInterface || type.IsAbstract ? Concrete.Where(type.IsAssignableFrom) : Concrete.Where(t => t == type))
            .Select(t => t.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .MaxBy(c => c.GetParameters().Length))
            .OfType<ConstructorInfo>()
            .SelectMany(c => c.GetParameters())
            .Select(p => Unwrap(p.ParameterType));

    private static Type Unwrap(Type type) =>
        type.IsGenericType && (type.GetGenericTypeDefinition() == typeof(IEnumerable<>) || type.GetGenericTypeDefinition() == typeof(Lazy<>))
            ? type.GetGenericArguments()[0]
            : type;
}
