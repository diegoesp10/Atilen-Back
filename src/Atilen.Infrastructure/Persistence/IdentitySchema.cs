using Atilen.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace Atilen.Infrastructure.Persistence;

// Las opciones de Identity que dan forma a su esquema, para los AppDbContext creados fuera del contenedor de la aplicación.
internal static class IdentitySchema
{
    public static IServiceProvider Services { get; } = new ServiceCollection()
        .AddOptions()
        .Configure<IdentityOptions>(IdentitySetup.Configure)
        .BuildServiceProvider();
}
