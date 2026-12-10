using System.Globalization;
using Atilen.Domain.Common;

namespace Atilen.Infrastructure.Backups;

// Cómo se escriben los resúmenes de las copias (/jobs, el correo de aviso, la línea de órdenes): en español sea cual sea
// la cultura del proceso, que en el contenedor no es la de la petición.
internal static class BackupText
{
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

    public static string Count(long value) => value.ToString("N0", Spanish);

    public static string Size(long bytes) => bytes switch
    {
        >= 1L << 30 => string.Create(Spanish, $"{bytes / (double)(1L << 30):0.0} GB"),
        >= 1L << 20 => string.Create(Spanish, $"{bytes / (double)(1L << 20):0} MB"),
        _ => string.Create(Spanish, $"{Math.Max(1, bytes / 1024)} KB"),
    };

    public static string Duration(TimeSpan elapsed) => elapsed < TimeSpan.FromMinutes(1)
        ? $"{Math.Max(1, (int)Math.Round(elapsed.TotalSeconds))} s"
        : $"{(int)Math.Round(elapsed.TotalMinutes, MidpointRounding.AwayFromZero)} min";

    public static string Date(DateTimeOffset at) => SpainTime.Local(at).ToString("d MMM yyyy, H:mm", Spanish);
}
