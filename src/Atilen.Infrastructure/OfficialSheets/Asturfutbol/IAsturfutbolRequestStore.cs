namespace Atilen.Infrastructure.OfficialSheets.Asturfutbol;

internal sealed record FederationResponse(byte[]? Content, string? ContentType);

internal sealed record FederationReservation(FederationResponse? Cached = null, DateTimeOffset? RetryAt = null, bool Spacing = false, int SessionEpoch = 0);

// Pausa de una web y su motivo; Kind es uno de PauseKinds.
internal sealed record ProviderPause(DateTimeOffset Until, string Kind, string Reason, bool NewSession = false);

// Límites de una web (su fila en FederationRequestStates): hoy solo asturfutbol.es. Además de los topes por hora y por
// día, las peticiones van en tandas de MaxRequestsPerBurst con un descanso de BurstRestMinutes entre una y otra.
internal sealed record SourceLimits(
    string Provider, bool Enabled, int RequestDelayMs, int MaxRequestsPerHour, int MaxRequestsPerDay, int MaxRequestsPerBurst = 0, int BurstRestMinutes = 0);

internal interface IAsturfutbolRequestStore
{
    // refresh: no se devuelve la copia guardada aunque siga vigente (todo lo demás, límites y tandas, igual).
    // maxAge: la copia guardada solo sirve si se descargó hace menos de eso (aunque no haya caducado).
    Task<FederationReservation> ReserveAsync(string key, string url, Guid lease, bool redirect, DateTimeOffset now, SourceLimits limits, CancellationToken ct, bool refresh = false, TimeSpan? maxAge = null);
    Task CompleteAsync(string provider, string key, FederationResponse response, DateTimeOffset fetchedAt, DateTimeOffset expiresAt, CancellationToken ct);
    Task FailAsync(string provider, string key, int? status, DateTimeOffset retryAt, ProviderPause? pause, CancellationToken ct);
    Task<ProviderPause> RejectAsync(string provider, string key, int? status, string what, DateTimeOffset now, TimeSpan firstPause, TimeSpan maxPause, CancellationToken ct);

    // Lo que haya guardado de esa página (aunque esté caducado), sin pedir nada a la web.
    Task<(byte[] Content, string? ContentType)?> PeekAsync(string key, CancellationToken ct);
}
