namespace Atilen.Application.Common;

// Borrar el fichero de algo que ya se ha quitado de la base (una foto, un documento). Si el almacén falla, el fichero queda
// como sobrante para la revisión del almacén: quien lo quitó ya no lo ve.
internal static class StoredFiles
{
    public static async Task DeleteQuietlyAsync(Func<string, CancellationToken, Task> delete, string? key)
    {
        if (key is null) return;
        try
        {
            await delete(key, CancellationToken.None);
        }
        catch (Exception)
        {
            // Ver arriba.
        }
    }
}
