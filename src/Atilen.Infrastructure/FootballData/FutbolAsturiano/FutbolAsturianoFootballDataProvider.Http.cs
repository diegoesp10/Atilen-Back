using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Atilen.Infrastructure.FootballData.FutbolAsturiano;

internal sealed partial class FutbolAsturianoFootballDataProvider
{
    // ---------------------------------------------------------------------------------------------
    // HTTP: paginación de la API REST de WordPress (cabeceras X-WP-Total / X-WP-TotalPages), ritmo y reintentos
    // ---------------------------------------------------------------------------------------------

    private sealed record Paged(List<JsonElement> Items, int Total);

    private async Task<Paged> GetPagedAsync(string pathAndQuery, CancellationToken cancellationToken)
    {
        var items = new List<JsonElement>();
        var separator = pathAndQuery.Contains('?') ? '&' : '?';
        var page = 1;
        var total = 0;
        int totalPages;

        do
        {
            using var response = await SendAsync($"{pathAndQuery}{separator}per_page={_settings.PageSize}&page={page}", Expected.Data, allowNotFound: false, cancellationToken);

            totalPages = HeaderInt(response!, "X-WP-TotalPages") ?? 1;
            if (page == 1) total = HeaderInt(response!, "X-WP-Total") ?? 0;

            await using var stream = await response!.Content.ReadAsStreamAsync(cancellationToken);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

            if (document.RootElement.ValueKind == JsonValueKind.Array)
                items.AddRange(document.RootElement.EnumerateArray().Select(e => e.Clone()));

            page++;
        }
        while (page <= totalPages);

        return new Paged(items, Math.Max(total, items.Count));
    }

    private static int? HeaderInt(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values) && int.TryParse(values.FirstOrDefault(), out var parsed) ? parsed : null;

    // Lo que se pide: datos de la API o la página de una entrada (un partido, una clasificación).
    private readonly record struct Expected(int? PostId)
    {
        public static Expected Data => new(null);

        public static Expected PageOf(int postId) => new(postId);

        public string Accept => PostId is null ? "application/json" : "text/html";
    }

    private async Task<HttpResponseMessage?> SendAsync(string pathAndQuery, Expected expected, bool allowNotFound, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            await ThrottleAsync(cancellationToken);

            HttpResponseMessage? response = null;
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, pathAndQuery);
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(expected.Accept));

                response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

                if (response.IsSuccessStatusCode)
                {
                    // futbolasturiano.es a veces lleva a una página de publicidad (una noticia, otro partido) con un 200 en
                    // lugar de lo pedido: se vuelve a pedir como cualquier fallo de la web y de esa página no se lee nada.
                    var elsewhere = await WrongPageAsync(response, request.RequestUri, expected, cancellationToken);
                    if (elsewhere is null)
                        return response;

                    response.Dispose();
                    if (attempt >= MaxRetries)
                        throw new HttpRequestException(
                            $"futbolasturiano.es mandó a otra página ({elsewhere}) en lugar de lo pedido ({pathAndQuery}) {MaxRetries} veces seguidas");

                    logger.LogWarning("futbolasturiano.es mandó {Path} a otra página ({Page}); reintento {Attempt}/{Max}",
                        pathAndQuery, elsewhere, attempt, MaxRetries);
                }
                else
                {
                    var status = (int)response.StatusCode;
                    response.Dispose();

                    if (allowNotFound && status == 404)
                        return null;

                    if (attempt >= MaxRetries || status is >= 400 and < 500 and not 429)
                        throw new HttpRequestException($"futbolasturiano.es respondió {status} a {pathAndQuery}");

                    logger.LogWarning("futbolasturiano.es respondió {Status} a {Path}; reintento {Attempt}/{Max}", status, pathAndQuery, attempt, MaxRetries);
                }
            }
            catch (HttpRequestException) when (attempt < MaxRetries && response is null)
            {
                logger.LogWarning("Error de red con futbolasturiano.es en {Path}; reintento {Attempt}/{Max}", pathAndQuery, attempt, MaxRetries);
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested && attempt < MaxRetries)
            {
                response?.Dispose();
                logger.LogWarning("Timeout con futbolasturiano.es en {Path}; reintento {Attempt}/{Max}", pathAndQuery, attempt, MaxRetries);
            }

            await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, attempt)), clock, cancellationToken);
        }
    }

    // Adónde ha llevado la web si no es lo pedido (null si lo es). `landed` es la dirección final: HttpClient sigue las
    // redirecciones solo. Los datos tienen que quedarse en la API y ser JSON; una página, ser la de su entrada.
    private async Task<string?> WrongPageAsync(HttpResponseMessage response, Uri? landed, Expected expected, CancellationToken cancellationToken)
    {
        var where = landed?.AbsoluteUri ?? "una página sin dirección";
        await response.Content.LoadIntoBufferAsync(cancellationToken);

        if (expected.PostId is { } postId)
            return WordPressPage.IsPost(await response.Content.ReadAsStringAsync(cancellationToken), postId) ? null : where;

        var api = http.BaseAddress?.AbsolutePath ?? "/";
        if (landed is not null && !landed.AbsolutePath.StartsWith(api, StringComparison.OrdinalIgnoreCase))
            return where;

        return StartsLikeJson(await response.Content.ReadAsStreamAsync(cancellationToken)) ? null : where;
    }

    // El contenido ya está en memoria y quien lo lea después recibe este mismo flujo: se deja al principio.
    private static bool StartsLikeJson(Stream content)
    {
        Span<byte> head = stackalloc byte[64];
        var read = content.Read(head);
        content.Position = 0;

        var start = head[..read];
        if (start.StartsWith(System.Text.Encoding.UTF8.Preamble)) start = start[System.Text.Encoding.UTF8.Preamble.Length..];
        var first = start.IndexOfAnyExcept(" \t\r\n"u8);
        return first >= 0 && start[first] is (byte)'[' or (byte)'{';
    }

    private async Task ThrottleAsync(CancellationToken cancellationToken)
    {
        var wait = TimeSpan.FromMilliseconds(_settings.RequestDelayMs) - (DateTimeOffset.UtcNow - _lastRequestAt);
        if (wait > TimeSpan.Zero)
            await Task.Delay(wait, cancellationToken);

        _lastRequestAt = DateTimeOffset.UtcNow;
    }
}
