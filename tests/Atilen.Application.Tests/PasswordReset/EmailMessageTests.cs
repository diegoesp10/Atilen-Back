using Atilen.Application.Abstractions.Email;
using Atilen.Application.Auth.PasswordReset;
using Atilen.Infrastructure.Email;
using Microsoft.Extensions.Logging.Abstractions;
using MimeKit;
using static Atilen.Application.Tests.PasswordReset.PasswordResetFixture;
using Options = Microsoft.Extensions.Options.Options;

namespace Atilen.Application.Tests.PasswordReset;

// Los correos: el HTML escapado, el logotipo, a quién van las respuestas y el .eml de la carpeta.
public class EmailMessageTests
{
    [Fact]
    public void The_html_of_the_emails_is_escaped_and_keeps_the_spanish_text()
    {
        var link = PasswordResetEmails.Link("pelayo@example.com", "https://atilen.test/contrasena-nueva#a<b>&c", TimeSpan.FromHours(1));
        Assert.Contains("https://atilen.test/contrasena-nueva#a&lt;b&gt;&amp;c", link.Html);
        Assert.DoesNotContain("#a<b>", link.Html);
        Assert.Contains("contraseña", link.Html);
        Assert.Contains("«", PasswordResetEmails.Changed("pelayo@example.com", Now, "https://atilen.test/recuperar-contrasena", withLink: false).Html);
    }

    // Las respuestas van al soporte salvo que el correo diga otra cosa (el acuerdo de un cambio de horario, a los clubes),
    // y el logotipo de la cabecera va dentro del propio correo.
    [Fact]
    public void Each_email_carries_its_logo_and_replies_go_to_support()
    {
        var options = new EmailOptions { From = "no-responder@atilen.com", ReplyTo = "soporte@atilen.com", WebUrl = "https://atilen.com" };
        var link = PasswordResetEmails.Link("pelayo@example.com", "https://atilen.com/contrasena-nueva#abc", TimeSpan.FromHours(1));

        var message = EmailComposer.Compose(link, options, Now);
        Assert.Equal("soporte@atilen.com", message.ReplyTo.Mailboxes.Single().Address);
        Assert.Contains("cid:" + EmailBranding.LogoContentId, message.HtmlBody);
        var logo = Assert.Single(message.BodyParts.OfType<MimePart>(), part => part.ContentId == EmailBranding.LogoContentId);
        Assert.Equal("image/png", logo.ContentType.MimeType);
        using (var decoded = new MemoryStream())
        {
            logo.Content!.DecodeTo(decoded);
            Assert.Equal(EmailLogo.Png, decoded.ToArray());
        }

        var clubs = EmailComposer.Compose(link with { ReplyTo = ["club@example.com"] }, options, Now);
        Assert.Equal("club@example.com", clubs.ReplyTo.Mailboxes.Single().Address);

        var plain = EmailComposer.Compose(new EmailMessage("pelayo@example.com", "Asunto", "Texto", "<p>Texto</p>"), options, Now);
        Assert.DoesNotContain(plain.BodyParts.OfType<MimePart>(), part => part.ContentType.MediaType == "image");
    }

    [Fact]
    public async Task The_folder_keeps_each_email_as_an_eml_file_that_any_mail_program_opens()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"tt-mail-{Guid.NewGuid():N}");
        try
        {
            var options = Options.Create(new EmailOptions { Provider = "folder", WebUrl = "http://localhost:5173", Folder = folder });
            var sender = new FolderEmailSender(options, new FakeTimeProvider(Now), NullLogger<FolderEmailSender>.Instance);
            var email = PasswordResetEmails.Link("pelayo@example.com", "http://localhost:5173/contrasena-nueva#abc", TimeSpan.FromHours(1));

            await sender.SendAsync(EmailComposer.Compose(email, options.Value, Now), default);

            var file = Assert.Single(Directory.GetFiles(folder, "*.eml"));
            var saved = await MimeMessage.LoadAsync(file);
            Assert.Equal(email.Subject, saved.Subject);
            Assert.Equal("pelayo@example.com", saved.To.Mailboxes.Single().Address);
            Assert.Equal(EmailOptions.FolderDefaultFrom, saved.From.Mailboxes.Single().Address);
            Assert.Equal("auto-generated", saved.Headers["Auto-Submitted"]);
            Assert.Contains("http://localhost:5173/contrasena-nueva#abc", saved.TextBody);
            Assert.Contains("Poner una contraseña nueva", saved.HtmlBody);
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }
}
