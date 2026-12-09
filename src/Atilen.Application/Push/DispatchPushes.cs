using Atilen.Application.Abstractions.Messaging;

namespace Atilen.Application.Push;

// More: la tanda iba llena y puede quedar algo detrás.
public sealed record PushDispatchResult(int Alerts, int Delivered, int Removed, int Skipped, bool More = false);

// Lo lanza el proceso de la API que manda las notificaciones de los avisos nuevos (no tiene ruta).
public sealed record DispatchPushesCommand : ICommand<PushDispatchResult>;
