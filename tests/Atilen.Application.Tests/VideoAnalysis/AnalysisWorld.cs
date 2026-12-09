using Atilen.Application.Abstractions.Videos;
using Atilen.Application.Videos.Analysis;
using Atilen.Domain.Matches;
using Atilen.Domain.OfficialSheets;
using Atilen.Domain.Teams;
using Atilen.Domain.Videos;
using Atilen.Infrastructure.Videos;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Atilen.Application.Tests.VideoAnalysis;

// Un partido del CD Vallobín con su vídeo ya comprimido y la cola de análisis del servicio de vídeo, con dos trabajadores
// que piden trabajo por /media/analyzer.
internal sealed class AnalysisWorld
{
    public static readonly DateTimeOffset Start = new(2026, 11, 6, 10, 0, 0, TimeSpan.Zero);

    public readonly FakeTimeProvider Clock = new(Start);
    public readonly FakeVideoStore Videos = new();
    public readonly FakeAnalysisStore Analyses = new();
    public readonly FakeAnalyzerHeartbeats Heartbeats = new();
    public OfficialMatchSheet? Sheet { get; set; }
    public readonly IOfficialSheetStore Sheets;
    public readonly FakeVideoJobs Jobs = new();
    public readonly CountingUnitOfWork UnitOfWork = new();
    public readonly Team Home = Team.Create("CD Vallobín", "VAL", null);
    public readonly Team Away = Team.Create("Real Titánico", "TIT", null);
    public readonly Match Match;
    public readonly VideoAnalysisQueue Queue;
    public readonly VideoAnalysisProcessor Processor;
    // El trabajador del equipo con la GPU y otro con otra clave en otro equipo.
    public readonly AnalyzerCaller Caller = new("local", "EQUIPO-GPU:4242");
    public readonly AnalyzerCaller Other = new("nube", "GPU-ALQUILADA:7");
    public string? OpenedKey;
    public bool FileMissing;
    // Con los vídeos en R2: el enlace firmado del almacén que devuelve DirectLinkAsync (en disco, null).
    public Uri? DirectLink;
    public string? LinkedKey;
    private readonly bool _away;

    public AnalysisWorld(bool enabled = true, bool away = false)
    {
        _away = away;
        Match = Match.Schedule(Guid.NewGuid(), 1, Home.Id, Away.Id, Start.AddDays(-3), null, null);
        var options = Options.Create(new VideoAnalysisOptions { Enabled = enabled, MaxAttempts = 2, LeaseMinutes = 10, DownloadLinkMinutes = 360 });
        var matches = Stub<IMatchStore>((name, _) => name == nameof(IMatchStore.GetByIdAsync) ? Task.FromResult<Match?>(Match) : throw new NotSupportedException(name));
        var teams = Stub<ITeamStore>((name, _) => name == nameof(ITeamStore.GetByIdsAsync) ? Task.FromResult<IReadOnlyList<Team>>([Home, Away]) : throw new NotSupportedException(name));
        Sheets = Stub<IOfficialSheetStore>((name, _) => name == nameof(IOfficialSheetStore.GetByMatchAsync) ? Task.FromResult(Sheet) : throw new NotSupportedException(name));
        var links = new AnalyzerVideoLinks(Options.Create(new Atilen.Infrastructure.Identity.JwtOptions { Key = "clave-de-pruebas-para-los-enlaces-del-trabajador" }));
        var storage = Stub<IVideoStorage>((name, args) => name switch
        {
            nameof(IVideoStorage.OpenReadAsync) => Open((string)args![0]!),
            nameof(IVideoStorage.DirectLinkAsync) => Link((string)args![0]!),
            _ => throw new NotSupportedException(name),
        });
        Queue = new VideoAnalysisQueue(Analyses, options, UnitOfWork, Clock);
        Processor = new VideoAnalysisProcessor(Analyses, Videos, matches, teams, Sheets, Heartbeats, links, storage, Jobs, options, UnitOfWork, Clock, NullLogger<VideoAnalysisProcessor>.Instance);
        Analyses.Videos = Videos;
    }

    // La caducidad y la firma del enlace de descarga que trae cada trabajo.
    public static (long Expires, string Signature) LinkParts(string downloadPath)
    {
        var query = downloadPath[(downloadPath.IndexOf('?') + 1)..].Split('&').Select(p => p.Split('=', 2)).ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1]));
        return (long.Parse(query["expires"], System.Globalization.CultureInfo.InvariantCulture), query["signature"]);
    }

    private Task<Stream> Open(string storageKey)
    {
        if (FileMissing) return Task.FromException<Stream>(new FileNotFoundException("No está en el almacenamiento", storageKey));
        OpenedKey = storageKey;
        return Task.FromResult<Stream>(new MemoryStream([0, 0, 0, 1]));
    }

    private Task<Uri?> Link(string storageKey)
    {
        if (DirectLink is not null) LinkedKey = storageKey;
        return Task.FromResult(DirectLink);
    }

    public MatchVideo Upload()
    {
        var video = MatchVideo.Upload(Guid.NewGuid(), _away ? Away.Id : Home.Id, Match.Id, Match.SeasonId, Guid.NewGuid(), VideoPart.Full,
            "Partido", "partido.mp4", "video/mp4", 6_000_000_000, "original.mp4", Start.AddMinutes(-90));
        Videos.Items.Add(video);
        return video;
    }

    public MatchVideo ReadyVideo()
    {
        var video = Upload();
        video.StartProcessing(Start.AddMinutes(-80));
        video.Compressed("comprimido.mp4", 3_000_000_000, "video/mp4", "partido.mp4", 5782, 1080, Start.AddMinutes(-10));
        return video;
    }
}
