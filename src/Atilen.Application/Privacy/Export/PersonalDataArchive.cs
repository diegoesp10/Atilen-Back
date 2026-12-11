using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Atilen.Application.Abstractions.Coaches;
using Atilen.Application.Abstractions.Medical;
using Atilen.Application.Abstractions.Teams;
using Atilen.Domain.Common;

namespace Atilen.Application.Privacy.Export;

// Dónde va cada fichero dentro del ZIP. Los nombres llevan delante su número para que dos con el mismo nombre no choquen.
public static class PersonalDataPaths
{
    public const string Data = "datos.json";
    public const string Readme = "LEEME.txt";

    private const int MaxNameLength = 80;

    // Los que no valen en un nombre de fichero de Windows, que es donde se suele abrir el ZIP, sea cual sea el servidor.
    private const string InvalidChars = "<>:\"/\\|?*";

    public static string Photo(string storageKey) => $"ficheros/foto{Path.GetExtension(storageKey)}";

    public static string QualificationDocument(int number, string fileName) => $"ficheros/titulaciones/{number:00}-{Safe(fileName)}";

    public static string InjuryDocument(int number, string fileName) => $"ficheros/lesiones/{number:00}-{Safe(fileName)}";

    private static string Safe(string fileName)
    {
        var name = new string([.. Path.GetFileName(fileName).Select(c => char.IsControl(c) || InvalidChars.Contains(c) ? '_' : c)]).Trim();
        if (name.Length == 0) name = "documento";
        if (name.Length <= MaxNameLength) return name;

        var extension = Path.GetExtension(name);
        return name[..(MaxNameLength - extension.Length)] + extension;
    }
}

// Escribe el ZIP de «Descargar mis datos» en un fichero temporal que se borra solo al cerrarlo: datos.json, los ficheros
// propios y un LEEME.txt que explica lo que hay. Lo que ya no está en su almacén no se incluye y el LEEME lo dice.
internal sealed class PersonalDataArchive(
    IPlayerPhotoStorage photos,
    IQualificationDocumentStorage qualifications,
    IInjuryDocumentStorage injuries)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

    public async Task<Stream> WriteAsync(PersonalDataSnapshot snapshot, CancellationToken cancellationToken)
    {
        var path = Path.Combine(Path.GetTempPath(), $"atilen-datos-{Guid.NewGuid():N}.zip");
        var stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.DeleteOnClose | FileOptions.Asynchronous);
        try
        {
            await using (var zip = await ZipArchive.CreateAsync(stream, ZipArchiveMode.Create, leaveOpen: true, entryNameEncoding: null, cancellationToken))
            {
                await using (var data = await zip.CreateEntry(PersonalDataPaths.Data, CompressionLevel.Optimal).OpenAsync(cancellationToken))
                    await JsonSerializer.SerializeAsync(data, snapshot.Data, Json, cancellationToken);

                var missing = new List<string>();
                foreach (var file in snapshot.Files)
                {
                    await using var content = await OpenAsync(file, cancellationToken);
                    if (content is null)
                    {
                        missing.Add(file.ArchivePath);
                        continue;
                    }

                    await using var target = await zip.CreateEntry(file.ArchivePath, CompressionLevel.Fastest).OpenAsync(cancellationToken);
                    await content.CopyToAsync(target, cancellationToken);
                }

                await using var readme = await zip.CreateEntry(PersonalDataPaths.Readme, CompressionLevel.Optimal).OpenAsync(cancellationToken);
                await using var writer = new StreamWriter(readme, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
                await writer.WriteAsync(Readme(snapshot.Data, missing));
            }

            stream.Position = 0;
            return stream;
        }
        catch
        {
            await stream.DisposeAsync();
            throw;
        }
    }

    private async Task<Stream?> OpenAsync(PersonalFile file, CancellationToken cancellationToken) => file.Source switch
    {
        PersonalFileSource.Photo => (await photos.OpenReadAsync(file.StorageKey, cancellationToken))?.Content,
        PersonalFileSource.QualificationDocument => await qualifications.OpenReadAsync(file.StorageKey, cancellationToken),
        PersonalFileSource.InjuryDocument => await injuries.OpenReadAsync(file.StorageKey, cancellationToken),
        _ => null,
    };

    private static string Readme(PersonalData data, List<string> missing)
    {
        var generated = SpainTime.Local(data.GeneratedAt).ToString("d 'de' MMMM 'de' yyyy, 'a las' HH:mm", Spanish);
        var text = new StringBuilder()
            .AppendLine("Tus datos en Atilen")
            .AppendLine(CultureInfo.InvariantCulture, $"Descargados el {generated} (hora de España) por {data.Account.Email}.")
            .AppendLine()
            .AppendLine("datos.json tiene todo lo que Atilen guarda de tu cuenta, en un formato que se abre con cualquier editor de")
            .AppendLine("texto y que otro servicio puede leer. Las fechas y horas van en UTC (ISO 8601), los importes en céntimos y los")
            .AppendLine("valores fijos (tipos, estados, funciones) con el nombre en inglés que usa la API de Atilen.")
            .AppendLine()
            .AppendLine("Qué hay en datos.json:")
            .AppendLine("- account: la cuenta (correo, tipo, alta, verificación y último cambio de contraseña).")
            .AppendLine("- player, coach o club: tu perfil.")
            .AppendLine("- license: tu licencia y sus pagos. Los datos de la tarjeta nunca pasan por Atilen: los guarda la pasarela de pago.")
            .AppendLine("- squads: las plantillas en las que estás o has estado, con el club, el equipo y la temporada.")
            .AppendLine("- injuries: tus lesiones, como las apuntó tu club, y sus documentos.")
            .AppendLine("- qualifications: tus titulaciones y su documento.")
            .AppendLine("- appointments: los nombramientos que te han dado o, si eres un club, los que has dado.")
            .AppendLine("- clubTeams: los equipos del club.")
            .AppendLine("- passesGiven, passesRedeemed, passRequests y passPurchases: los pases que has dado, canjeado, pedido y comprado.")
            .AppendLine("- payouts: los cobros del saldo del club.")
            .AppendLine("- follows: los equipos y jugadores que sigues, con tus notas.")
            .AppendLine("- exercises y plannedSessions: tu biblioteca de ejercicios y tu planificación.")
            .AppendLine("- highlights: tus jugadas destacadas. Cada vídeo se ve en Atilen; aquí va la lista.")
            .AppendLine("- videos: los vídeos de partido que has subido. Los vídeos se descargan desde Atilen; aquí va la lista.")
            .AppendLine("- alerts: tus avisos.")
            .AppendLine("- sessions: los inicios de sesión de la cuenta.")
            .AppendLine("- pushDevices: los dispositivos con las notificaciones activadas.")
            .AppendLine("- passkeys: los dispositivos con los que entras con huella o cara (su nombre y cuándo los diste de alta; tu huella y tu cara nunca salen de ellos).")
            .AppendLine("- cookieConsents: lo que elegiste sobre las cookies con la sesión iniciada.")
            .AppendLine("- activity: lo que has hecho y queda en el registro de actividad (cambios de contraseña, pagos, pases...).")
            .AppendLine()
            .AppendLine("La carpeta ficheros tiene tu foto, los documentos de tus titulaciones y los de tus lesiones.")
            .AppendLine();

        if (missing.Count > 0)
        {
            text.AppendLine("Estos ficheros ya no estaban guardados y no se han podido incluir:");
            foreach (var path in missing) text.AppendLine(CultureInfo.InvariantCulture, $"- {path}");
            text.AppendLine();
        }

        return text
            .AppendLine("Las actas, las estadísticas y las convocatorias de los equipos las lleva cada club y se consultan en Atilen.")
            .AppendLine("Para cualquier duda sobre tus datos, escribe a la dirección que da la política de privacidad de Atilen.")
            .ToString();
    }
}
