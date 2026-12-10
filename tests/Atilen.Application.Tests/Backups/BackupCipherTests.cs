using System.Security.Cryptography;
using Atilen.Infrastructure.Backups;

namespace Atilen.Application.Tests.Backups;

// El cifrado de cada archivo de una copia: lo que entra sale igual, y un archivo tocado o con otra clave no se lee.
public sealed class BackupCipherTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("atilen-cifrado-").FullName;
    private readonly byte[] _key = RandomNumberGenerator.GetBytes(BackupCipher.KeySize);

    [Fact]
    public async Task What_goes_in_comes_out_the_same_and_compressed()
    {
        var original = Write("original.bin", [.. Enumerable.Repeat("La misma frase repetida comprime bien. "u8.ToArray(), 20_000).SelectMany(b => b)]);

        await BackupCipher.EncryptFileAsync(original, Path("cifrado"), _key, CancellationToken.None);
        await BackupCipher.DecryptFileAsync(Path("cifrado"), Path("descifrado"), _key, CancellationToken.None);

        Assert.Equal(await File.ReadAllBytesAsync(original), await File.ReadAllBytesAsync(Path("descifrado")));
        Assert.True(new FileInfo(Path("cifrado")).Length < new FileInfo(original).Length / 10);
    }

    [Fact]
    public async Task Two_copies_of_the_same_file_never_look_alike()
    {
        var original = Write("original.bin", RandomNumberGenerator.GetBytes(4096));

        await BackupCipher.EncryptFileAsync(original, Path("uno"), _key, CancellationToken.None);
        await BackupCipher.EncryptFileAsync(original, Path("dos"), _key, CancellationToken.None);

        Assert.NotEqual(await File.ReadAllBytesAsync(Path("uno")), await File.ReadAllBytesAsync(Path("dos")));
    }

    [Theory]
    [InlineData(10)]
    [InlineData(70)]
    [InlineData(-1)]
    public async Task A_touched_byte_anywhere_stops_it_before_writing_anything(int position)
    {
        var original = Write("original.bin", RandomNumberGenerator.GetBytes(100_000));
        await BackupCipher.EncryptFileAsync(original, Path("cifrado"), _key, CancellationToken.None);
        var bytes = await File.ReadAllBytesAsync(Path("cifrado"));
        bytes[position < 0 ? bytes.Length - 1 : position] ^= 0x01;
        await File.WriteAllBytesAsync(Path("cifrado"), bytes);

        await Assert.ThrowsAsync<BackupIntegrityException>(() =>
            BackupCipher.DecryptFileAsync(Path("cifrado"), Path("descifrado"), _key, CancellationToken.None));
        Assert.False(File.Exists(Path("descifrado")));
    }

    [Fact]
    public async Task Another_key_cannot_read_it()
    {
        var original = Write("original.bin", RandomNumberGenerator.GetBytes(1000));
        await BackupCipher.EncryptFileAsync(original, Path("cifrado"), _key, CancellationToken.None);

        await Assert.ThrowsAsync<BackupIntegrityException>(() =>
            BackupCipher.DecryptFileAsync(Path("cifrado"), Path("descifrado"), RandomNumberGenerator.GetBytes(BackupCipher.KeySize), CancellationToken.None));
    }

    [Fact]
    public async Task A_cut_file_is_not_read()
    {
        var original = Write("original.bin", RandomNumberGenerator.GetBytes(1000));
        await BackupCipher.EncryptFileAsync(original, Path("cifrado"), _key, CancellationToken.None);
        var bytes = await File.ReadAllBytesAsync(Path("cifrado"));
        await File.WriteAllBytesAsync(Path("cortado"), bytes[..40]);

        await Assert.ThrowsAsync<BackupIntegrityException>(() =>
            BackupCipher.DecryptFileAsync(Path("cortado"), Path("descifrado"), _key, CancellationToken.None));
    }

    [Fact]
    public void The_key_fingerprint_names_the_key_without_giving_it_away()
    {
        var id = BackupCipher.KeyId(_key);

        Assert.Matches("^[0-9a-f]{12}$", id);
        Assert.Equal(id, BackupCipher.KeyId([.. _key]));
        Assert.NotEqual(id, BackupCipher.KeyId(RandomNumberGenerator.GetBytes(BackupCipher.KeySize)));
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string Path(string name) => System.IO.Path.Combine(_folder, name);

    private string Write(string name, byte[] content)
    {
        File.WriteAllBytes(Path(name), content);
        return Path(name);
    }
}
