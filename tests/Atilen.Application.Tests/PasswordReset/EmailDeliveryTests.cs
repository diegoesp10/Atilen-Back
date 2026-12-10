using System.Net.Sockets;
using Atilen.Application.Abstractions.Email;
using Atilen.Application.Admin;
using Atilen.Infrastructure.Email;
using MailKit.Net.Smtp;
using Microsoft.Extensions.Logging.Abstractions;
using static Atilen.Application.Tests.PasswordReset.PasswordResetFixture;
using Options = Microsoft.Extensions.Options.Options;

namespace Atilen.Application.Tests.PasswordReset;

// El envío de los correos: los ajustes, la lista de direcciones en pruebas, la prueba del administrador y los
// reintentos.
public class EmailDeliveryTests
{
    private static readonly string[] ListedRecipients = ["@atilen.com", "pelayo@example.com"];
    private static readonly string[] RecipientsFromEnv = ["@atilen.com", "persona@gmail.example", "otra@example.com"];

    [Fact]
    public void Email_settings_say_why_no_email_can_be_sent()
    {
        Assert.Contains("Email:WebUrl", new EmailOptions { Provider = "folder" }.Problem());
        Assert.Null(new EmailOptions { Provider = "folder", WebUrl = "http://localhost:5173" }.Problem());
        Assert.Equal(EmailOptions.FolderDefaultFrom, new EmailOptions { Provider = "folder" }.Sender);

        var smtp = new EmailOptions { WebUrl = "https://atilen.com" };
        Assert.Contains("Email:Smtp:Host", smtp.Problem());
        smtp.Smtp.Host = "smtp.ejemplo.com";
        Assert.Contains("Email:From", smtp.Problem());
        smtp.From = "no-responder@atilen.com";
        Assert.Contains("Email:Smtp:UserName", smtp.Problem());
        smtp.Smtp.UserName = "buzon@atilen.com";
        Assert.Null(smtp.Problem());
        smtp.Smtp.Security = MailKit.Security.SecureSocketOptions.None;
        Assert.Contains("nunca sin cifrar", smtp.Problem());
        Assert.Contains("Email:Provider", new EmailOptions { Provider = "otro", WebUrl = "https://atilen.com" }.Problem());

        // En pruebas sin el buzón todo va a la carpeta: no falta nada.
        Assert.Null(new EmailOptions { WebUrl = "http://localhost:5173", OnlyTo = ["@atilen.com"] }.Problem());
    }

    // Pruebas con el servidor de verdad: solo salen los correos a las direcciones o dominios de la lista, y solo con el
    // buzón puesto; el resto se queda en la carpeta y dice por qué. Fuera de pruebas salen todos, y con Provider folder
    // ninguno.
    [Fact]
    public void In_tests_only_the_listed_addresses_reach_the_server()
    {
        var tests = new EmailOptions { From = "no-responder@atilen.com", WebUrl = "http://localhost:5173", OnlyTo = [" @atilen.com ", "", "pelayo@example.com"], Smtp = { Host = "smtppro.zoho.eu" } };
        Assert.Equal(ListedRecipients, tests.TestRecipients);
        Assert.Equal("folder", tests.Mode);
        var (route, why) = tests.RouteFor("soporte@atilen.com");
        Assert.Equal(EmailRoute.Folder, route);
        Assert.Contains("TT_SMTP_USER", why);

        tests.Smtp.UserName = "buzon@atilen.com";
        Assert.Equal("test", tests.Mode);
        Assert.Equal((EmailRoute.Server, (string?)null), tests.RouteFor("Soporte@Atilen.com"));
        Assert.Equal((EmailRoute.Server, (string?)null), tests.RouteFor(" pelayo@example.com"));
        Assert.True(tests.Allows("prueba@atilen.com"));
        Assert.False(tests.Allows("@atilen.com"));
        Assert.False(tests.Allows("alguien@falsoatilen.com.es"));
        Assert.False(tests.Allows("otro@example.com"));
        (route, why) = tests.RouteFor("ana@datosfake.test");
        Assert.Equal(EmailRoute.Folder, route);
        Assert.Contains("@atilen.com, pelayo@example.com", why);

        // Desde el .env llegan varias en un solo elemento, separadas por comas; vacío no cuenta.
        var extra = new EmailOptions { OnlyTo = ["@atilen.com", " persona@gmail.example; otra@example.com ,@ATILEN.com", ""] };
        Assert.Equal(RecipientsFromEnv, extra.TestRecipients);
        Assert.True(extra.Allows("persona@gmail.example"));
        Assert.False(new EmailOptions { OnlyTo = ["", " "] }.IsTestMode);

        var live = new EmailOptions { From = "no-responder@atilen.com", WebUrl = "https://atilen.com", Smtp = { Host = "smtppro.zoho.eu", UserName = "buzon@atilen.com" } };
        Assert.Equal("live", live.Mode);
        Assert.Equal((EmailRoute.Server, (string?)null), live.RouteFor("ana@datosfake.test"));

        var folder = new EmailOptions { Provider = "folder", WebUrl = "http://localhost:5173", OnlyTo = ["@atilen.com"] };
        Assert.Equal("folder", folder.Mode);
        Assert.Equal(EmailRoute.Folder, folder.RouteFor("soporte@atilen.com").Route);
    }

    // La prueba del administrador: un ejemplo de cada correo, en el momento, por el mismo camino que los de la cola. Con
    // la carpeta, se guardan y lo dice; sin configurar, no sale ninguno y dice por qué.
    [Fact]
    public async Task The_admin_test_sends_a_sample_of_each_email_and_says_what_happened()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"tt-mail-{Guid.NewGuid():N}");
        try
        {
            var options = Options.Create(new EmailOptions { From = "no-responder@atilen.com", ReplyTo = "soporte@atilen.com", WebUrl = "http://localhost:5173", Folder = folder, OnlyTo = ["@atilen.com"], Smtp = { Host = "smtppro.zoho.eu", Port = 465, Security = MailKit.Security.SecureSocketOptions.SslOnConnect } });
            var delivery = Delivery(options);

            var setup = delivery.Setup();
            Assert.Equal(("folder", "smtppro.zoho.eu:465 (SslOnConnect)", "no-responder@atilen.com", "soporte@atilen.com", false, (string?)null),
                (setup.Mode, setup.Server, setup.Sender, setup.ReplyTo, setup.HasCredentials, setup.Problem));
            Assert.Equal("@atilen.com", Assert.Single(setup.OnlyTo));

            var handler = new SendTestEmailsHandler(delivery, new FakeOutbox(), new FakeTimeProvider(Now));
            var result = await handler.Handle(new SendTestEmailsCommand(" soporte@atilen.com "), default);

            Assert.Equal("soporte@atilen.com", result.To);
            Assert.Equal(5, result.Results.Count);
            Assert.All(result.Results, sample =>
            {
                Assert.Equal(EmailOutcome.Saved, sample.Outcome);
                Assert.StartsWith("Prueba · ", sample.Subject);
                Assert.Contains("TT_SMTP_USER", sample.Detail);
            });
            Assert.Equal(5, Directory.GetFiles(folder, "*.eml").Length);

            var broken = Delivery(Options.Create(new EmailOptions { WebUrl = "https://atilen.com" }));
            var failed = await broken.SendNowAsync(new EmailMessage("soporte@atilen.com", "Asunto", "Texto", "<p>Texto</p>"), default);
            Assert.Equal(EmailOutcome.Failed, failed.Outcome);
            Assert.Contains("Email:Smtp:Host", failed.Detail);
            Assert.Contains("Email:Smtp:Host", broken.Setup().Problem);
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task A_passing_failure_is_retried_and_a_rejected_address_is_not()
    {
        var options = Options.Create(new EmailOptions { From = "no-responder@atilen.com", WebUrl = "https://atilen.com", Smtp = { Host = "smtp.ejemplo.com" } });
        var email = new EmailMessage("pelayo@example.com", "Asunto", "Texto", "<p>Texto</p>");

        var flaky = new FlakySender(new SocketException(), new IOException("cortado"));
        await Worker(options, flaky).DeliverAsync(email, default);
        Assert.Equal(3, flaky.Attempts);
        Assert.True(flaky.Delivered);

        var rejected = new FlakySender(new SmtpCommandException(SmtpErrorCode.RecipientNotAccepted, SmtpStatusCode.MailboxUnavailable, "550 no existe"));
        await Worker(options, rejected).DeliverAsync(email, default);
        Assert.Equal(1, rejected.Attempts);
        Assert.False(rejected.Delivered);

        var unusable = new FlakySender();
        await Worker(options, unusable).DeliverAsync(email with { To = "esto no es un correo" }, default);
        Assert.Equal(0, unusable.Attempts);

        Assert.Equal("p***@example.com", EmailMask.Mask("pelayo@example.com"));
    }

    private static EmailDelivery Delivery(Microsoft.Extensions.Options.IOptions<EmailOptions> options)
    {
        var clock = new FakeTimeProvider(Now);
        var sender = new RoutingEmailSender(options, new FolderEmailSender(options, clock, NullLogger<FolderEmailSender>.Instance), new SmtpEmailSender(options));
        return new EmailDelivery(options, sender, clock, NullLogger<EmailDelivery>.Instance);
    }

    // Los reintentos esperan con TimeProvider: aquí, sin esperar.
    private static EmailOutboxWorker Worker(Microsoft.Extensions.Options.IOptions<EmailOptions> options, IEmailSender sender) =>
        new(new EmailOutbox(options), sender, options, new InstantTimers(), NullLogger<EmailOutboxWorker>.Instance);
}
