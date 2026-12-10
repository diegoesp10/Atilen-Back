using Atilen.Application.Abstractions.Identity;
using Atilen.Infrastructure.Identity;
using Atilen.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Options = Microsoft.Extensions.Options.Options;

namespace Atilen.Application.Tests.PasswordReset;

// Identity de verdad, con el token del enlace como en la API, sobre una base temporal que se borra al terminar.
internal sealed class PasswordResetFixture : IAsyncDisposable
{
    public static readonly DateTimeOffset Now = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);

    private readonly ServiceProvider _provider;
    private readonly AsyncServiceScope _scope;

    private PasswordResetFixture(ServiceProvider provider)
    {
        _provider = provider;
        _scope = provider.CreateAsyncScope();
        Clock = (FakeTimeProvider)provider.GetRequiredService<TimeProvider>();
        Sessions = provider.GetRequiredService<SessionStamps>();
        Users = _scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Identity = new IdentityService(Users, _scope.ServiceProvider.GetRequiredService<AppDbContext>(), Sessions, Options.Create(new AccountLockoutOptions()), Clock, provider.GetRequiredService<ILogger<IdentityService>>());
    }

    public FakeTimeProvider Clock { get; }
    public SessionStamps Sessions { get; }
    public UserManager<ApplicationUser> Users { get; }
    public IdentityService Identity { get; }

    public async Task<Guid> RegisterAsync(string email, string password)
    {
        var userId = await Identity.CreateUserAsync(email, password, default);
        await Identity.ConfirmUserAsync(userId, default);
        await _scope.ServiceProvider.GetRequiredService<AppDbContext>().SaveChangesAsync();
        return userId;
    }

    public async Task MakeAdminAsync(Guid userId)
    {
        var roles = _scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        if (!await roles.RoleExistsAsync(AuthClaims.AdminRole)) await roles.CreateAsync(new IdentityRole<Guid>(AuthClaims.AdminRole));
        await Users.AddToRoleAsync((await Users.FindByIdAsync(userId.ToString()))!, AuthClaims.AdminRole);
    }

    public void EndRequest() => _scope.ServiceProvider.GetRequiredService<AppDbContext>().ChangeTracker.Clear();

    public static async Task<PasswordResetFixture> CreateAsync(TimeSpan linkLifetime)
    {
        var database = $"Atilen_PasswordReset_{Guid.NewGuid():N}";
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMemoryCache();
        services.AddSingleton<TimeProvider>(new FakeTimeProvider(Now));
        services.AddDbContext<AppDbContext>(o => o.UseSqlServer(
            $"Server=localhost;Database={database};Integrated Security=True;TrustServerCertificate=True;Connect Timeout=10"));
        services.AddDataProtection();
        services.AddIdentityCore<ApplicationUser>(IdentitySetup.Configure)
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddPasswordValidator<PasswordRulesValidator>()
            .AddTokenProvider<DataProtectorTokenProvider<ApplicationUser>>(TokenOptions.DefaultProvider)
            .AddTokenProvider<VerificationLinkTokenProvider>(VerificationLinkTokenProvider.ProviderName);
        services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = linkLifetime);
        services.Configure<PasswordHasherOptions>(IdentitySetup.ConfigureHasher);
        services.AddSingleton<SessionStamps>();

        var provider = services.BuildServiceProvider();
        await using (var scope = provider.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
        return new PasswordResetFixture(provider);
    }

    public async ValueTask DisposeAsync()
    {
        await _scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureDeletedAsync();
        await _scope.DisposeAsync();
        await _provider.DisposeAsync();
    }
}
