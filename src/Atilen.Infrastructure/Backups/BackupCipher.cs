using System.IO.Compression;
using System.Security.Cryptography;

namespace Atilen.Infrastructure.Backups;

// Cada archivo de una copia se comprime (gzip) y se cifra con AES-256-CBC, y lo cifrado se firma con HMAC-SHA256 (cifrar
// y luego firmar), con dos claves sacadas por HKDF de la clave de las copias y una sal nueva en cada archivo. Al descifrar
// se comprueba la firma del archivo entero antes de descifrar nada: uno dañado o cifrado con otra clave no se lee a medias.
// Formato: «ATCOPIA1» | sal (16) | IV (16) | firma (32) | datos cifrados. La firma va delante (se escribe al final,
// volviendo atrás) para que los datos lleguen hasta el final del archivo y se puedan leer de un tirón.
internal static class BackupCipher
{
    public const int KeySize = 32;

    private const int SaltSize = 16;
    private const int IvSize = 16;
    private const int TagSize = 32;
    private const int BufferSize = 1 << 20;
    private static readonly byte[] Magic = "ATCOPIA1"u8.ToArray();
    private static readonly int TagOffset = Magic.Length + SaltSize + IvSize;
    private static readonly int HeaderSize = TagOffset + TagSize;
    private static readonly byte[] CipherInfo = "atilen-copia-cifrado"u8.ToArray();
    private static readonly byte[] MacInfo = "atilen-copia-firma"u8.ToArray();

    // Huella corta de la clave, que va en el índice de cada copia: dice con qué clave se cifró sin descubrirla.
    public static string KeyId(byte[] key) => Convert.ToHexStringLower(SHA256.HashData(key))[..12];

    public static async Task EncryptFileAsync(string source, string target, byte[] key, CancellationToken cancellationToken)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var iv = RandomNumberGenerator.GetBytes(IvSize);
        var (cipherKey, macKey) = Derive(key, salt);

        await using var output = new FileStream(target, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, BufferSize, useAsync: true);
        await output.WriteAsync(Magic, cancellationToken);
        await output.WriteAsync(salt, cancellationToken);
        await output.WriteAsync(iv, cancellationToken);
        await output.WriteAsync(new byte[TagSize], cancellationToken);

        using (var aes = Aes.Create())
        {
            aes.Key = cipherKey;
            aes.IV = iv;
            await using var crypto = new CryptoStream(output, aes.CreateEncryptor(), CryptoStreamMode.Write, leaveOpen: true);
            await using (var gzip = new GZipStream(crypto, CompressionLevel.Optimal, leaveOpen: true))
            await using (var input = OpenRead(source))
                await input.CopyToAsync(gzip, cancellationToken);
            await crypto.FlushFinalBlockAsync(cancellationToken);
        }

        var tag = await TagAsync(output, macKey, salt, iv, cancellationToken);
        output.Position = TagOffset;
        await output.WriteAsync(tag, cancellationToken);
    }

    public static async Task DecryptFileAsync(string source, string target, byte[] key, CancellationToken cancellationToken)
    {
        await using var input = OpenRead(source);
        if (input.Length < HeaderSize) throw new BackupIntegrityException("el archivo está incompleto");
        var header = new byte[HeaderSize];
        await input.ReadExactlyAsync(header, cancellationToken);
        if (!header.AsSpan(0, Magic.Length).SequenceEqual(Magic)) throw new BackupIntegrityException("no es un archivo de una copia de Atilen");

        var salt = header[Magic.Length..(Magic.Length + SaltSize)];
        var iv = header[(Magic.Length + SaltSize)..TagOffset];
        var (cipherKey, macKey) = Derive(key, salt);
        var expected = await TagAsync(input, macKey, salt, iv, cancellationToken);
        if (!CryptographicOperations.FixedTimeEquals(expected, header.AsSpan(TagOffset, TagSize)))
            throw new BackupIntegrityException("el archivo está dañado o se cifró con otra clave");

        input.Position = HeaderSize;
        using var aes = Aes.Create();
        aes.Key = cipherKey;
        aes.IV = iv;
        await using var crypto = new CryptoStream(input, aes.CreateDecryptor(), CryptoStreamMode.Read, leaveOpen: true);
        await using var gzip = new GZipStream(crypto, CompressionMode.Decompress);
        await using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, useAsync: true);
        await gzip.CopyToAsync(output, cancellationToken);
    }

    private static (byte[] Cipher, byte[] Mac) Derive(byte[] key, byte[] salt) => (
        HKDF.DeriveKey(HashAlgorithmName.SHA256, key, KeySize, salt, CipherInfo),
        HKDF.DeriveKey(HashAlgorithmName.SHA256, key, KeySize, salt, MacInfo));

    // La firma de la cabecera (sin la firma) y de todo lo cifrado, que llega hasta el final del archivo.
    private static async Task<byte[]> TagAsync(Stream stream, byte[] macKey, byte[] salt, byte[] iv, CancellationToken cancellationToken)
    {
        using var mac = IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, macKey);
        mac.AppendData(Magic);
        mac.AppendData(salt);
        mac.AppendData(iv);
        stream.Position = HeaderSize;
        var buffer = new byte[BufferSize];
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
            mac.AppendData(buffer, 0, read);
        return mac.GetHashAndReset();
    }

    private static FileStream OpenRead(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true);
}

// Un archivo de una copia que no se puede leer: dañado, incompleto o cifrado con otra clave.
public sealed class BackupIntegrityException(string message) : Exception(message);
