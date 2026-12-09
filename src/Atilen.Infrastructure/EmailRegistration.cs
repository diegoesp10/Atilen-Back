using Atilen.Application.Abstractions.Email;
using Atilen.Infrastructure.Email;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Atilen.Infrastructure;

internal static class EmailRegistration
{
    // Correo: la cola la tiene cualquier proceso (los handlers que encolan se registran en todos), pero solo la API la
    // vacía (EmailOutboxWorker). Cada correo sale por el servidor SMTP o se queda en la carpeta según Email
    // (RoutingEmailSender); la prueba del administrador va por el mismo camino, sin la cola (IEmailDelivery).
    public static void AddEmail(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<EmailOptions>().Bind(configuration.GetSection(EmailOptions.SectionName));
        services.AddSingleton<EmailOutbox>();
        services.AddSingleton<IEmailOutbox>(sp => sp.GetRequiredService<EmailOutbox>());
        services.AddSingleton<FolderEmailSender>();
        services.AddSingleton<SmtpEmailSender>();
        services.AddSingleton<RoutingEmailSender>();
        services.AddSingleton<IEmailSender>(sp => sp.GetRequiredService<RoutingEmailSender>());
        services.AddSingleton<IEmailDelivery, EmailDelivery>();
    }
}
