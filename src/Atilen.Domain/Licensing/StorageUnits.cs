namespace Atilen.Domain.Licensing;

// Los GB del espacio de vídeo son decimales (10^9 bytes), como los factura Cloudflare R2.
public static class StorageUnits
{
    public const long BytesPerGb = 1_000_000_000;
    public const long BytesPerMb = 1_000_000;

    public static long Gb(long gb) => gb * BytesPerGb;

    // «4,8 GB» o «350 MB», para los mensajes.
    public static string Text(long bytes)
    {
        var es = System.Globalization.CultureInfo.GetCultureInfo("es-ES");
        if (bytes >= BytesPerGb)
        {
            var gb = (decimal)bytes / BytesPerGb;
            return (gb >= 100 ? gb.ToString("0", es) : gb.ToString("0.#", es)) + " GB";
        }
        return Math.Max(0, (long)Math.Ceiling((decimal)bytes / BytesPerMb)).ToString("0", es) + " MB";
    }
}
