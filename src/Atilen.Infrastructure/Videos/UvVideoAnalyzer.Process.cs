using System.Diagnostics;
using System.Text;
using Atilen.Application.Abstractions.Videos;
using Atilen.Domain.Videos;

namespace Atilen.Infrastructure.Videos;

internal sealed partial class UvVideoAnalyzer
{
    internal sealed record ProcessResult(int ExitCode, string StderrTail);

    // Lanza el proceso y lee lo que cuenta (avance, estado y registro) hasta que termina. La salida de error va entera a
    // `stderrPath`. Se mata con todo su árbol si se cancela, si pasa `timeout` (sin contar el tiempo en pausa) o si pasa
    // `inactivity` sin escribir ninguna línea (en pausa el analizador sigue dando señales); estos dos últimos, con un
    // VideoAnalysisException que lo explica. Las órdenes de `control` le llegan por su entrada estándar.
    internal static async Task<ProcessResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        string stderrPath,
        TimeSpan timeout,
        TimeSpan? inactivity,
        Func<VideoAnalysisUpdate, CancellationToken, Task> report,
        CancellationToken cancellationToken,
        Action<string>? log = null,
        VideoAnalysisControl? control = null)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var clock = new PausableDeadline(deadline, timeout);
        using var idle = new CancellationTokenSource();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token, idle.Token);

        using var process = Start(fileName, arguments, workingDirectory);
        ChildProcessJob.TryAssign(process);

        var input = new CommandWriter(process);
        void OnControl(bool paused)
        {
            clock.Pause(paused);
            input.Send(paused ? PauseCommand : ResumeCommand);
        }
        if (control is not null)
        {
            control.Changed += OnControl;
            if (control.Paused) OnControl(true);
        }

        var activity = new OutputActivity();
        using var stderr = new StderrSink(stderrPath);
        var errors = CollectAsync(process.StandardError, stderr, activity);
        var watchdog = WatchInactivityAsync(activity, inactivity, idle, stop.Token);
        var lastPercent = -1;

        try
        {
            while (await process.StandardOutput.ReadLineAsync(stop.Token) is { } line)
            {
                activity.Touch();
                if (ProgressPercent(line) is { } percent)
                {
                    if (percent == lastPercent) continue;
                    lastPercent = percent;
                    await report(new VideoAnalysisUpdate(Percent: percent), cancellationToken);
                }
                else if (LiveState(line) is { } live)
                {
                    await report(new VideoAnalysisUpdate(Live: live), cancellationToken);
                }
                else if (LogLine(line) is { } entry)
                {
                    log?.Invoke(entry);
                    await report(new VideoAnalysisUpdate(Log: entry), cancellationToken);
                }
                else if (line.Length > 0)
                {
                    log?.Invoke(line);
                }
            }

            await process.WaitForExitAsync(stop.Token);
        }
        catch
        {
            Kill(process);
            if (!cancellationToken.IsCancellationRequested && idle.IsCancellationRequested)
                throw new VideoAnalysisException(VideoAnalysisFailureCause.Hung,
                    $"El analizador lleva {Describe(inactivity!.Value)} sin dar señales (ni avance ni mensajes): se ha dado por colgado y se ha parado. {Trim(stderr.Tail)}".TrimEnd());
            if (!cancellationToken.IsCancellationRequested && deadline.IsCancellationRequested)
                throw new VideoAnalysisException(VideoAnalysisFailureCause.TimedOut, $"El analizador superó el tiempo máximo de {Describe(timeout)}.");
            throw;
        }
        finally
        {
            if (control is not null) control.Changed -= OnControl;
            input.Close();
            await stop.CancelAsync();
            await watchdog;
            await errors;
        }

        return new ProcessResult(process.ExitCode, stderr.Tail);
    }

    private static async Task CollectAsync(StreamReader reader, StderrSink into, OutputActivity activity)
    {
        var buffer = new char[4096];
        int read;
        while ((read = await reader.ReadAsync(buffer, 0, buffer.Length)) > 0)
        {
            activity.Touch();
            into.Append(buffer, read);
        }
    }

    private static async Task WatchInactivityAsync(OutputActivity activity, TimeSpan? limit, CancellationTokenSource idle, CancellationToken cancellationToken)
    {
        if (limit is not { } max) return;
        var every = TimeSpan.FromSeconds(Math.Clamp(max.TotalSeconds / 4, 0.5, 30));
        try
        {
            while (true)
            {
                await Task.Delay(every, cancellationToken);
                if (activity.Quiet < max) continue;
                await idle.CancelAsync();
                return;
            }
        }
        catch (OperationCanceledException)
        {
            // El proceso terminó (o se paró por otra cosa).
        }
    }

    private static string Describe(TimeSpan span) =>
        span.TotalMinutes >= 1
            ? $"{Math.Round(span.TotalMinutes):0} minutos"
            : $"{Math.Max(1, Math.Round(span.TotalSeconds)):0} segundos";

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

    // Las órdenes para el analizador, por su entrada estándar. Si el proceso ya ha terminado no pasa nada.
    private sealed class CommandWriter(Process process)
    {
        private readonly Lock _lock = new();
        private bool _closed;

        public void Send(string command)
        {
            lock (_lock)
            {
                if (_closed) return;
                try
                {
                    process.StandardInput.WriteLine(command);
                    process.StandardInput.Flush();
                }
                catch (Exception ex) when (ex is IOException or InvalidOperationException or ObjectDisposedException)
                {
                    _closed = true;
                }
            }
        }

        public void Close()
        {
            lock (_lock)
            {
                if (_closed) return;
                _closed = true;
                try
                {
                    process.StandardInput.Close();
                }
                catch (Exception ex) when (ex is IOException or InvalidOperationException or ObjectDisposedException)
                {
                    // Ya estaba cerrada.
                }
            }
        }
    }

    // El tiempo máximo del análisis, parado mientras está en pausa: una pausa larga no lo da por pasado de tiempo.
    private sealed class PausableDeadline
    {
        private readonly Lock _lock = new();
        private readonly CancellationTokenSource _source;
        private TimeSpan _remaining;
        private long _since = Environment.TickCount64;
        private bool _paused;

        public PausableDeadline(CancellationTokenSource source, TimeSpan timeout)
        {
            _source = source;
            _remaining = timeout;
            source.CancelAfter(timeout);
        }

        public void Pause(bool paused)
        {
            lock (_lock)
            {
                if (_paused == paused) return;
                var now = Environment.TickCount64;
                try
                {
                    if (paused)
                    {
                        _remaining -= TimeSpan.FromMilliseconds(now - _since);
                        _source.CancelAfter(Timeout.InfiniteTimeSpan);
                    }
                    else
                    {
                        _source.CancelAfter(_remaining > TimeSpan.Zero ? _remaining : TimeSpan.Zero);
                    }
                }
                catch (ObjectDisposedException)
                {
                    return;
                }
                _since = now;
                _paused = paused;
            }
        }
    }

    // Cuándo escribió el proceso por última vez (en cualquiera de sus dos salidas).
    private sealed class OutputActivity
    {
        private long _last = Environment.TickCount64;

        public void Touch() => Interlocked.Exchange(ref _last, Environment.TickCount64);

        public TimeSpan Quiet => TimeSpan.FromMilliseconds(Environment.TickCount64 - Interlocked.Read(ref _last));
    }

    // La salida de error: entera al fichero y las últimas líneas en memoria, para el mensaje del fallo.
    private sealed class StderrSink : IDisposable
    {
        private readonly Lock _lock = new();
        private readonly StringBuilder _tail = new();
        private StreamWriter? _file;

        public StderrSink(string path)
        {
            try
            {
                _file = new StreamWriter(path, append: false, new UTF8Encoding(false)) { AutoFlush = true };
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _file = null;
            }
        }

        public string Tail
        {
            get
            {
                lock (_lock) return _tail.ToString();
            }
        }

        public void Append(char[] buffer, int count)
        {
            lock (_lock)
            {
                _tail.Append(buffer, 0, count);
                if (_tail.Length > StderrTail) _tail.Remove(0, _tail.Length - StderrTail);
                try
                {
                    _file?.Write(buffer, 0, count);
                }
                catch (IOException)
                {
                    // Sin disco para el fichero: se sigue con la cola en memoria.
                    _file = null;
                }
            }
        }

        public void Dispose()
        {
            lock (_lock)
            {
                _file?.Dispose();
                _file = null;
            }
        }
    }
}
