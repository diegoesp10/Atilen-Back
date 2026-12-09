using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Atilen.Application.Abstractions.Videos;
using Atilen.Application.Videos.Analysis;
using Atilen.Infrastructure.Videos.AnalysisWorker;
using Microsoft.Extensions.Logging.Abstractions;

namespace Atilen.Application.Tests.VideoAnalysis.Worker;

// El trabajador de análisis en el equipo con la GPU: solo habla con /media/analyzer por HTTPS.
// Su cliente de la API: la dirección, la clave, los reintentos, los errores y la descarga por partes.
public class AnalyzerApiClientTests
{
    [Theory]
    [InlineData("https://atilen.com", "https://atilen.com/")]
    [InlineData("https://app.example.com/tt/", "https://app.example.com/tt/")]
    [InlineData("http://127.0.0.1:8180", "http://127.0.0.1:8180/")]
    [InlineData("http://localhost:8180", "http://localhost:8180/")]
    [InlineData("http://pruebas-sesion.localhost:8180", "http://pruebas-sesion.localhost:8180/")]
    [InlineData("http://atilen.com", null)]
    [InlineData("https://usuario:clave@atilen.com", null)]
    [InlineData("https://atilen.com/?a=1", null)]
    [InlineData("ftp://atilen.com", null)]
    [InlineData("", null)]
    public void The_key_only_travels_unencrypted_inside_this_computer(string server, string? expected) =>
        Assert.Equal(expected, AnalysisWorkerRegistration.ServerAddress(server)?.ToString());

    [Fact]
    public async Task Every_call_carries_the_key_and_the_process_and_hangs_from_the_address_of_the_app()
    {
        var server = new FakeServer((_, _) => Json(HttpStatusCode.OK, """{ "command": "Pause" }"""));
        var client = Client(server);

        Assert.Equal(AnalyzerCommand.Pause, await client.ReportAsync(Guid.Empty, new AnalyzerReport(10), default));

        var seen = server.Seen.Single();
        Assert.Equal(("POST", $"https://app.example.com/tt/media/analyzer/jobs/{Guid.Empty}/report"), (seen.Method, seen.Uri));
        Assert.Equal(("Analyzer clave-del-trabajador", AnalyzerInstance.Current), (seen.Authorization, seen.Instance));
    }

    [Fact]
    public async Task Nothing_in_the_queue_is_no_job_and_a_full_one_brings_everything_the_analyzer_needs()
    {
        var job = WorkerWorld.Job();
        var server = new FakeServer((_, n) => n == 1
            ? new HttpResponseMessage(HttpStatusCode.NoContent)
            : Json(HttpStatusCode.OK, System.Text.Json.JsonSerializer.Serialize(job, AnalyzerApiClient.JsonOptions)));
        var client = Client(server);

        Assert.Null(await client.ClaimAsync(default));
        var claimed = await client.ClaimAsync(default);

        Assert.Equal((job.AnalysisId, job.Label, job.Video.DownloadPath, job.JobRunId), (claimed!.AnalysisId, claimed.Label, claimed.Video.DownloadPath, claimed.JobRunId));
    }

    [Fact]
    public async Task Too_many_calls_waits_what_the_server_says_and_tries_again()
    {
        var server = new FakeServer((_, n) => n == 1
            ? new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Headers = { RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(1)) } }
            : Json(HttpStatusCode.OK, """{ "recovered": 2 }"""));

        var response = await Client(server).HeartbeatAsync(new AnalyzerHeartbeatRequest(DateTimeOffset.UtcNow, Fresh: true), default);

        Assert.Equal((2, 2), (response.Recovered, server.Seen.Count));
    }

    [Fact]
    public async Task A_rejected_key_a_passing_error_and_a_refused_result_are_told_apart()
    {
        var status = HttpStatusCode.Unauthorized;
        var body = "";
        var server = new FakeServer((_, _) => Json(status, body));
        var client = Client(server);

        await Assert.ThrowsAsync<AnalyzerKeyRejectedException>(() => client.ClaimAsync(default));

        status = HttpStatusCode.ServiceUnavailable;
        body = """{ "title": "No disponible", "detail": "Se está reiniciando" }""";
        var passing = await Assert.ThrowsAsync<AnalyzerServerException>(() => client.ClaimAsync(default));
        Assert.True(passing.Transient);
        Assert.Contains("Se está reiniciando", passing.Message);

        status = HttpStatusCode.BadRequest;
        body = """{ "title": "Datos no válidos", "errors": { "Crops": ["Los recortes juntos no pueden pasar de 12 MB."] } }""";
        var refused = await Assert.ThrowsAsync<AnalyzerServerException>(() => client.CompleteAsync(Guid.Empty, VideoAnalysisSamples.Result(null), default));
        Assert.False(refused.Transient);
        Assert.Contains("12 MB", refused.Message);
    }

    [Fact]
    public async Task A_cut_download_goes_on_where_it_stopped_and_a_complete_one_is_not_asked_again()
    {
        using var disk = new TempFolder();
        var video = Enumerable.Range(0, 1000).Select(i => (byte)i).ToArray();
        var server = new FakeServer((request, n) =>
        {
            if (n == 1)
            {
                // Se corta a los 400 bytes de los 1000 que anuncia.
                var cut = new ByteArrayContent(video[..400]);
                cut.Headers.ContentLength = video.Length;
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = cut };
            }
            var from = (int)request.Headers.Range!.Ranges.Single().From!.Value;
            var rest = new ByteArrayContent(video[from..]);
            rest.Headers.ContentRange = new ContentRangeHeaderValue(from, video.Length - 1, video.Length);
            return new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = rest };
        });
        var client = Client(server);
        var part = Path.Combine(disk.Path, "video.part");
        var job = WorkerWorld.Job(size: video.Length);

        var cut = await Assert.ThrowsAsync<AnalyzerServerException>(() => client.DownloadAsync(job, part, null, default));
        Assert.True(cut.Transient);
        Assert.Equal(400, new FileInfo(part).Length);

        Assert.Equal(1000, await client.DownloadAsync(job, part, null, default));
        Assert.Equal(video, File.ReadAllBytes(part));
        Assert.Equal(("GET", "https://app.example.com/tt/media/videos/x/analysis/download?expires=1&signature=a", "bytes=400-"),
            (server.Seen[1].Method, server.Seen[1].Uri, server.Seen[1].Range));

        // Ya estaba entero: el servidor contesta 416 con el tamaño y no se baja nada más.
        server.Respond = (_, _) => new HttpResponseMessage(HttpStatusCode.RequestedRangeNotSatisfiable)
        {
            Content = new ByteArrayContent([]) { Headers = { ContentRange = new ContentRangeHeaderValue(video.Length) } },
        };
        Assert.Equal(1000, await client.DownloadAsync(job, part, null, default));

        server.Respond = (_, _) => new HttpResponseMessage(HttpStatusCode.NotFound);
        await Assert.ThrowsAsync<AnalyzerJobGoneException>(() => client.DownloadAsync(job, Path.Combine(disk.Path, "otro.part"), null, default));
    }

    private static AnalyzerApiClient Client(FakeServer server)
    {
        var http = new HttpClient(server);
        AnalysisWorkerRegistration.Configure(http, new AnalysisWorkerOptions { Server = "https://app.example.com/tt", Key = "clave-del-trabajador" });
        return new AnalyzerApiClient(http, WorkerWorld.Fast, NullLogger<AnalyzerApiClient>.Instance);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}
