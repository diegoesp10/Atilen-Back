using System.Diagnostics;
using System.Text;
using Atilen.Application.Abstractions.Videos;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Atilen.Infrastructure.Videos;

// ffmpeg y ffprobe como procesos del sistema (en Docker van en la imagen del servicio de vídeo). El avance se lee de
// -progress en la salida estándar; los errores, de la salida de error. La entrada puede ser un enlace firmado del almacén:
// nunca aparece en los errores que se guardan o se registran (daría acceso al archivo mientras no caduca).
internal sealed partial class FfmpegTranscoder(IOptions<VideoProcessingOptions> options, ILogger<FfmpegTranscoder> logger) : IVideoTranscoder, IVideoClipper
{
    private const int StderrTail = 4000;
    // Microsegundos sin respuesta del almacén tras los que ffmpeg da la lectura por perdida (y la reintenta).
    private const string NetworkTimeoutMicroseconds = "30000000";
    private static readonly TimeSpan DurationTolerance = TimeSpan.FromSeconds(2);

    private bool? _available;

    public bool IsAvailable => _available ??= ToolsRespond();

    public Task<VideoProbe> ProbeAsync(string source, CancellationToken cancellationToken) => ProbeFileAsync(source, cancellationToken);

    public async Task<long> SampleBitrateAsync(
        string source, string workFile, TranscodeProfile profile, IReadOnlyList<double> starts, double seconds, CancellationToken cancellationToken)
    {
        if (starts.Count == 0 || seconds <= 0) throw new ArgumentException("Hace falta al menos un trozo de prueba.", nameof(starts));
        long bytes = 0;
        try
        {
            foreach (var start in starts)
            {
                await RunFfmpegAsync(Arguments(source, workFile, profile, start, seconds), seconds, static (_, _) => Task.CompletedTask, cancellationToken);
                bytes += new FileInfo(workFile).Length;
                TryDelete(workFile);
            }
        }
        finally
        {
            TryDelete(workFile);
        }
        return (long)(bytes * 8 / (seconds * starts.Count));
    }

    public async Task<TranscodeResult> TranscodeAsync(
        string source, string output, TranscodeProfile profile, Func<int, CancellationToken, Task> progress, CancellationToken cancellationToken)
    {
        var input = await ProbeFileAsync(source, cancellationToken);

        try
        {
            await RunFfmpegAsync(Arguments(source, output, profile), input.DurationSeconds, progress, cancellationToken);

            var result = await ProbeFileAsync(output, cancellationToken);
            if (Math.Abs(result.DurationSeconds - input.DurationSeconds) > DurationTolerance.TotalSeconds)
                throw new VideoTranscodeException($"El comprimido dura {Describe(result.DurationSeconds)} y el original {Describe(input.DurationSeconds)}: no se da por bueno.");

            return new TranscodeResult(new FileInfo(output).Length, result.DurationSeconds, result.Height);
        }
        catch
        {
            TryDelete(output);
            throw;
        }
    }

    public async Task<ClipResult> CutAsync(
        string source, string output, double startSeconds, double seconds, TranscodeProfile profile, CancellationToken cancellationToken)
    {
        try
        {
            await RunFfmpegAsync(ClipArguments(source, output, profile, startSeconds, seconds), seconds, static (_, _) => Task.CompletedTask, cancellationToken);

            var result = await ProbeFileAsync(output, cancellationToken);
            if (result.DurationSeconds < seconds - DurationTolerance.TotalSeconds)
                throw new VideoTranscodeException($"La jugada recortada dura {result.DurationSeconds:0.#} s y se pidieron {seconds:0.#} s: el tramo se sale del vídeo.");
            return new ClipResult(new FileInfo(output).Length, result.DurationSeconds, result.Height);
        }
        catch
        {
            TryDelete(output);
            throw;
        }
    }

    public async Task<byte[]> PosterAsync(string clip, string workFile, double atSeconds, int height, CancellationToken cancellationToken)
    {
        try
        {
            var (exitCode, _, stderr) = await RunAsync(options.Value.FfmpegPath, PosterArguments(clip, workFile, atSeconds, height), TimeSpan.FromMinutes(1), cancellationToken);
            if (exitCode != 0 || !File.Exists(workFile))
                throw new VideoTranscodeException($"ffmpeg no sacó la portada ({exitCode}): {Trim(stderr)}");
            return await File.ReadAllBytesAsync(workFile, cancellationToken);
        }
        finally
        {
            TryDelete(workFile);
        }
    }

    private async Task<VideoProbe> ProbeFileAsync(string source, CancellationToken cancellationToken)
    {
        string[] network = IsLink(source) ? ["-rw_timeout", NetworkTimeoutMicroseconds] : [];
        var (exitCode, stdout, stderr) = await RunAsync(options.Value.FfprobePath,
            ["-v", "error", .. network, "-print_format", "json", "-show_format", "-show_streams", source], TimeSpan.FromMinutes(2), cancellationToken);
        if (exitCode != 0)
            throw new VideoTranscodeException($"ffprobe devolvió {exitCode}: {Trim(stderr)}");
        return ParseProbe(stdout);
    }

    private async Task RunFfmpegAsync(IReadOnlyList<string> arguments, double durationSeconds, Func<int, CancellationToken, Task> progress, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(Math.Max(1, options.Value.TimeoutMinutes)));

        using var process = Start(options.Value.FfmpegPath, arguments);
        var stderr = new StringBuilder();
        var errors = CollectAsync(process.StandardError, stderr);
        var lastPercent = -1;

        try
        {
            while (await process.StandardOutput.ReadLineAsync(timeout.Token) is { } line)
            {
                if (ProgressSeconds(line) is not { } seconds || durationSeconds <= 0) continue;
                var percent = Math.Clamp((int)Math.Floor(seconds / durationSeconds * 100), 0, 99);
                if (percent == lastPercent) continue;
                lastPercent = percent;
                await progress(percent, cancellationToken);
            }

            await process.WaitForExitAsync(timeout.Token);
        }
        catch
        {
            Kill(process);
            if (!cancellationToken.IsCancellationRequested && timeout.IsCancellationRequested)
                throw new VideoTranscodeException($"ffmpeg superó el tiempo máximo de {options.Value.TimeoutMinutes} minutos.");
            throw;
        }
        finally
        {
            await errors;
        }

        // Si ffmpeg muere porque el servicio se está parando (lo matan con él), no es un fallo del vídeo: vuelve a la cola.
        cancellationToken.ThrowIfCancellationRequested();
        if (process.ExitCode != 0)
            throw new VideoTranscodeException($"ffmpeg devolvió {process.ExitCode}: {Trim(stderr.ToString())}");
    }

    private static async Task<(int ExitCode, string Stdout, string Stderr)> RunAsync(string fileName, IReadOnlyList<string> arguments, TimeSpan limit, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(limit);
        using var process = Start(fileName, arguments);
        var stdout = new StringBuilder();
        var stderr = new StringBuilder();
        var reads = Task.WhenAll(CollectAsync(process.StandardOutput, stdout, int.MaxValue), CollectAsync(process.StandardError, stderr));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch
        {
            Kill(process);
            throw;
        }
        await reads;
        return (process.ExitCode, stdout.ToString(), stderr.ToString());
    }

    private static Process Start(string fileName, IReadOnlyList<string> arguments)
    {
        var info = new ProcessStartInfo(fileName)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        return Process.Start(info) ?? throw new VideoTranscodeException($"No se pudo arrancar {fileName}.");
    }

    private static async Task CollectAsync(StreamReader reader, StringBuilder into, int keep = StderrTail)
    {
        var buffer = new char[4096];
        int read;
        while ((read = await reader.ReadAsync(buffer, 0, buffer.Length)) > 0)
        {
            into.Append(buffer, 0, read);
            if (into.Length > keep) into.Remove(0, into.Length - keep);
        }
    }

    private static void Kill(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // Ya había terminado.
        }
    }

    private bool ToolsRespond()
    {
        foreach (var tool in new[] { options.Value.FfmpegPath, options.Value.FfprobePath })
        {
            try
            {
                using var process = Start(tool, ["-version"]);
                process.StandardOutput.ReadToEnd();
                process.StandardError.ReadToEnd();
                if (!process.WaitForExit(TimeSpan.FromSeconds(15)) || process.ExitCode != 0)
                {
                    logger.LogWarning("{Tool} no responde: los vídeos se quedarán sin comprimir", tool);
                    return false;
                }
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or VideoTranscodeException or InvalidOperationException)
            {
                logger.LogWarning("{Tool} no está instalado o no se encuentra ({Error}): los vídeos se quedarán sin comprimir", tool, ex.Message);
                return false;
            }
        }
        return true;
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (IOException)
        {
            // Lo limpia el servicio al arrancar.
        }
    }
}
