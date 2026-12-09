using Atilen.Application.Abstractions.Email;

namespace Atilen.Application.Tests.Support;

// La cola de correo de la prueba: guarda lo que se encola o, sin correo configurado, lo rechaza.
internal sealed class FakeOutbox(bool available = true) : IEmailOutbox
{
    public List<EmailMessage> Sent { get; } = [];
    public bool Available => available;

    public bool Enqueue(EmailMessage message)
    {
        if (!available) return false;
        Sent.Add(message);
        return true;
    }

    public string WebLink(string pathAndFragment) => "https://atilen.test" + pathAndFragment;
}
