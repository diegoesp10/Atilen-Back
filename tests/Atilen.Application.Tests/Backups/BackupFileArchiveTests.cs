using System.Formats.Tar;
using Atilen.Infrastructure.Backups;

namespace Atilen.Application.Tests.Backups;

// Los ficheros de una copia: entran los de cada carpeta menos los excluidos, cada uno con la etiqueta de su carpeta, y al
// restaurar vuelven a la carpeta de esa etiqueta, aunque esté en otra ruta, sin salirse nunca de ella.
public sealed class BackupFileArchiveTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("atilen-ficheros-").FullName;

    [Fact]
    public async Task Each_file_goes_back_to_the_folder_of_its_label()
    {
        Write("api/data/crests/1.png", "escudo");
        Write("api/data/medical/club/parte.pdf", "parte médico");
        Write("api/data/videos/trabajo.mp4", "vídeo a medio comprimir");
        Write("api/keys/key-1.xml", "clave");
        var sources = new[] { new BackupSource("data", Path("api/data")), new BackupSource(BackupFileArchive.KeysLabel, Path("api/keys")) };

        var created = await BackupFileArchive.CreateAsync(Path("ficheros.tar"), sources, [Path("api/data/videos")], CancellationToken.None);
        var inside = await BackupFileArchive.InspectAsync(Path("ficheros.tar"), CancellationToken.None);
        var restored = await BackupFileArchive.ExtractAsync(Path("ficheros.tar"),
            [new BackupSource("data", Path("nuevo/datos")), new BackupSource(BackupFileArchive.KeysLabel, Path("nuevo/claves"))], CancellationToken.None);

        Assert.Equal((3, created.Bytes), (created.Files, inside.Bytes));
        Assert.Equal(3, inside.Files);
        Assert.Empty(created.Skipped);
        Assert.Equal((3, 0), (restored.Files, restored.Skipped.Count));
        Assert.Equal("escudo", Read("nuevo/datos/crests/1.png"));
        Assert.Equal("parte médico", Read("nuevo/datos/medical/club/parte.pdf"));
        Assert.Equal("clave", Read("nuevo/claves/key-1.xml"));
        Assert.False(File.Exists(Path("nuevo/datos/videos/trabajo.mp4")));
    }

    [Fact]
    public async Task A_label_without_a_folder_here_stays_out()
    {
        Write("api/keys/key-1.xml", "clave");
        await BackupFileArchive.CreateAsync(Path("ficheros.tar"), [new BackupSource(BackupFileArchive.KeysLabel, Path("api/keys"))], [], CancellationToken.None);

        var restored = await BackupFileArchive.ExtractAsync(Path("ficheros.tar"), [new BackupSource("data", Path("nuevo/datos"))], CancellationToken.None);

        Assert.Equal(0, restored.Files);
        Assert.Equal(["claves/key-1.xml"], restored.Skipped);
    }

    [Fact]
    public async Task A_name_that_climbs_out_of_its_folder_is_never_written()
    {
        await using (var output = File.Create(Path("malo.tar")))
        await using (var tar = new TarWriter(output, TarEntryFormat.Pax))
        {
            var entry = new PaxTarEntry(TarEntryType.RegularFile, "data/../../fuera.txt") { DataStream = new MemoryStream("fuera"u8.ToArray()) };
            await tar.WriteEntryAsync(entry);
        }

        var restored = await BackupFileArchive.ExtractAsync(Path("malo.tar"), [new BackupSource("data", Path("nuevo/datos"))], CancellationToken.None);

        Assert.Equal(0, restored.Files);
        Assert.False(File.Exists(Path("fuera.txt")));
        Assert.False(File.Exists(System.IO.Path.Combine(Directory.GetParent(_root)!.FullName, "fuera.txt")));
    }

    [Fact]
    public async Task A_missing_folder_is_simply_empty()
    {
        var created = await BackupFileArchive.CreateAsync(Path("ficheros.tar"), [new BackupSource("data", Path("no-existe"))], [], CancellationToken.None);

        Assert.Equal((0, 0L), (created.Files, created.Bytes));
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Path(string relative) => System.IO.Path.Combine(_root, relative.Replace('/', System.IO.Path.DirectorySeparatorChar));

    private void Write(string relative, string content)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path(relative))!);
        File.WriteAllText(Path(relative), content);
    }

    private string Read(string relative) => File.ReadAllText(Path(relative));
}
