using Atilen.Application.Abstractions.Videos;
using Atilen.Application.Videos.Processing;
using Atilen.Domain.Matches;
using Atilen.Domain.Teams;
using Atilen.Domain.Videos;
using Microsoft.Extensions.Logging.Abstractions;

namespace Atilen.Application.Tests.VideoProcessing;

internal sealed class VideoProcessingWorld
{
    public static readonly DateTimeOffset Start = new(2026, 11, 5, 10, 0, 0, TimeSpan.Zero);

    public readonly FakeTimeProvider Clock = new(Start);
    public readonly FakeVideoStore Videos = new();
    public readonly FakeStorage Storage = new();
    public readonly FakeTranscoder Transcoder = new();
    public readonly FakeVideoJobs Jobs = new();
    public readonly CountingUnitOfWork UnitOfWork = new();
    public readonly FakeAnalysisStore Analyses = new();
    public readonly VideoProcessor Processor;
    private readonly Match _match;

    // Con el análisis desactivado (como en Docker) la compresión no deja nada en la cola de análisis.
    public VideoProcessingWorld(int maxAttempts = 2, bool analysis = false)
    {
        var home = Team.Create("CD Vallobín", "VAL", null);
        var away = Team.Create("Real Titánico", "TIT", null);
        _match = Match.Schedule(Guid.NewGuid(), 1, home.Id, away.Id, Start.AddDays(-3), null, null);
        var matches = Stub<IMatchStore>((name, _) => name == nameof(IMatchStore.GetByIdAsync) ? Task.FromResult<Match?>(_match) : throw new NotSupportedException(name));
        var teams = Stub<ITeamStore>((name, _) => name == nameof(ITeamStore.GetByIdsAsync) ? Task.FromResult<IReadOnlyList<Team>>([home, away]) : throw new NotSupportedException(name));
        var clubs = Stub<Domain.Clubs.IClubStore>((name, _) => name == nameof(Domain.Clubs.IClubStore.GetByTeamAsync) ? Task.FromResult<Domain.Clubs.Club?>(null) : throw new NotSupportedException(name));
        var analysisQueue = new Videos.Analysis.VideoAnalysisQueue(
            Analyses, Microsoft.Extensions.Options.Options.Create(new VideoAnalysisOptions { Enabled = analysis }), UnitOfWork, Clock);
        Processor = new VideoProcessor(Videos, matches, teams, clubs, Storage, Transcoder, Jobs, analysisQueue,
            Microsoft.Extensions.Options.Options.Create(new VideoProcessingOptions { MaxAttempts = maxAttempts }), UnitOfWork, Clock, NullLogger<VideoProcessor>.Instance);
    }

    public MatchVideo Upload()
    {
        var video = MatchVideo.Upload(Guid.NewGuid(), _match.HomeTeamId, _match.Id, _match.SeasonId, Guid.NewGuid(), VideoPart.Full,
            "Partido", "partido.webm", "video/webm", 6_000_000_000, "original.webm", Start.AddMinutes(-5));
        Videos.Items.Add(video);
        return video;
    }
}
