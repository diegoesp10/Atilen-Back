using Atilen.Application.Abstractions.Push;
using Atilen.Domain.Push;

namespace Atilen.Application.Tests.PushNotifications;

internal sealed class FakeSender : IPushSender
{
    public bool Configured { get; set; } = true;
    public bool IsConfigured => Configured;
    public List<(PushDevice Device, PushMessage Message)> Sent { get; } = [];
    public Dictionary<string, Queue<PushDelivery>> Answers { get; } = [];

    public Task<PushDelivery> SendAsync(PushDevice device, PushMessage message, CancellationToken cancellationToken = default)
    {
        Sent.Add((device, message));
        return Task.FromResult(Answers.TryGetValue(device.Endpoint, out var answers) && answers.Count > 0 ? answers.Dequeue() : PushDelivery.Delivered);
    }
}
