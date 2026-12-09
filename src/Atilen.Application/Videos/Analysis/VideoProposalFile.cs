using System.Text.Json;
using System.Text.Json.Serialization;
using Atilen.Domain.OfficialSheets;

namespace Atilen.Application.Videos.Analysis;

// La lectura de acta-propuesta.json (ver VideoProposal): el archivo tal como lo escribe el analizador, con sus nombres
// en español, y cómo se pasa a la propuesta.
internal static class VideoProposalFile
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { NumberHandling = JsonNumberHandling.AllowReadingFromString };

    public static VideoProposal Parse(string json)
    {
        var file = JsonSerializer.Deserialize<FileDto>(json, Json) ?? new FileDto();

        var teams = (file.Equipos ?? [])
            .Where(t => t.Id is 0 or 1)
            .GroupBy(t => t.Id)
            .Select(g => g.First())
            .OrderBy(t => t.Id)
            .Select(t =>
            {
                var s = t.TeamStats ?? new TeamStatsDto();
                var shots = Count(s.ShotsFor);
                return new VideoProposalTeam(
                    t.Id,
                    Side(t.Lado),
                    Color(t.Color),
                    s.PossessionPct is { } possession ? Math.Clamp(possession, 0, 100) : null,
                    Confidence(s.PossessionConfidence),
                    s.PossessionBallPct is { } ballPct ? Math.Clamp(Math.Round(ballPct, 1), 0, 100) : null,
                    shots,
                    Math.Min(Count(s.ShotsOnTargetFor), shots),
                    Count(s.CornersFor),
                    Count(s.ThrowInsFor),
                    Count(s.GoalKicksFor),
                    Count(s.GoalsFor),
                    Count(s.FoulsCommitted),
                    Count(s.OffsidesFor))
                {
                    Moments = TeamMoments(t.Momentos),
                };
            })
            .ToList();

        var players = (file.Jugadores ?? [])
            .Where(p => p.Tracklet >= 0 && p.Equipo is 0 or 1)
            .GroupBy(p => p.Tracklet)
            .Select(g => g.First())
            .Select(p =>
            {
                var a = p.Propuesta ?? new ActionsDto();
                var shots = Count(a.Shots);
                var passes = Count(a.Passes);
                return new VideoProposalPlayer(
                    p.Tracklet,
                    p.Equipo!.Value,
                    p.Portero,
                    string.IsNullOrWhiteSpace(p.Recorte) ? null : p.Recorte.Replace('\\', '/'),
                    Count(p.MinutosALaVista),
                    p.Desde ?? "",
                    p.Hasta ?? "",
                    Count(p.DistanciaM),
                    p.Dorsal is >= 1 and <= 99 ? p.Dorsal : p.DorsalLlm is >= 1 and <= 99 ? p.DorsalLlm : null,
                    new VideoPlayerActions(
                        shots,
                        Math.Min(Count(a.ShotsOnTarget), shots),
                        Count(a.Goals),
                        Count(a.Saves),
                        Count(a.Recoveries),
                        Count(a.BallLosses),
                        passes,
                        passes + Count(a.PassesFailed),
                        Count(a.Touches),
                        Count(a.Fouls),
                        Count(a.FoulsReceived),
                        Count(a.Offsides),
                        Count(a.Distributions)))
                {
                    ShirtFromVideo = p.Dorsal is >= 1 and <= 99,
                    SheetName = string.IsNullOrWhiteSpace(p.NombreActa) ? null : p.NombreActa.Trim(),
                    ShirtConfidence = p.ConfianzaDorsal is { } c ? Math.Clamp(Math.Round(c, 2), 0, 1) : null,
                    Pieces = Math.Max(1, p.Tramos ?? 1),
                    Moments = PlayerMoments(p.Momentos),
                };
            })
            .ToList();

        var unidentified = (file.Calidad?.SinIdentificarS ?? [])
            .Where(kv => kv.Key is "0" or "1")
            .ToDictionary(kv => int.Parse(kv.Key, System.Globalization.CultureInfo.InvariantCulture), kv => (int)Math.Round(Math.Max(0, kv.Value)));
        return new VideoProposal(teams, players, file.Identificados == true && players.Any(p => p.ShirtFromVideo))
        {
            UnidentifiedSeconds = unidentified,
            BallInPlay = ReadBallInPlay(file.Calidad?.BalonEnJuego),
        };
    }

    private static int Count(int? value) => Math.Max(0, value ?? 0);

    private static decimal Percent(decimal value) => Math.Clamp(Math.Round(value, 1), 0, 100);

    // Lo que tiene trayectoria incluye lo visto: si el archivo dice menos, no cuadra y se sube a lo visto.
    private static VideoBallInPlay? ReadBallInPlay(BallInPlayDto? b) => b is { EnJuegoPct: { } inPlay, VistoPct: { } seen, TrayectoriaPct: { } tracked }
        ? new VideoBallInPlay(Percent(inPlay), Percent(seen), Math.Max(Percent(seen), Percent(tracked)))
        : null;

    // Ningún dato de un partido llega a tantas veces: una lista más larga no es de fiar y se recorta.
    private const int MaxMoments = 2000;

    private static VideoTeamMoments? TeamMoments(TeamMomentsDto? m) => m is null
        ? null
        : new VideoTeamMoments(Seconds(m.Shots), Seconds(m.ShotsOnTarget), Seconds(m.Goals), Seconds(m.Corners), Seconds(m.ThrowIns), Seconds(m.GoalKicks), Seconds(m.Fouls), Seconds(m.Offsides));

    private static VideoPlayerMoments? PlayerMoments(PlayerMomentsDto? m) => m is null
        ? null
        : new VideoPlayerMoments(
            Seconds(m.Shots), Seconds(m.ShotsOnTarget), Seconds(m.Goals), Seconds(m.Saves), Seconds(m.Recoveries), Seconds(m.BallLosses),
            Seconds(m.Passes), Seconds(m.PassesFailed), Seconds(m.Fouls), Seconds(m.FoulsReceived), Seconds(m.Offsides))
        {
            Distributions = Seconds(m.Distributions),
        };

    // Segundos del archivo de vídeo, en orden y a la décima; lo que no es un segundo (vacío o negativo) se descarta.
    private static IReadOnlyList<decimal> Seconds(List<decimal?>? values) => values is null
        ? []
        : values.OfType<decimal>().Where(v => v >= 0).Select(v => Math.Round(v, 1)).Order().Take(MaxMoments).ToList();

    private static MatchSide? Side(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "local" => MatchSide.Home,
        "visitante" => MatchSide.Away,
        _ => null,
    };

    private static string? Color(string? value) =>
        value is { Length: 7 } && value[0] == '#' && value.Skip(1).All(Uri.IsHexDigit) ? value.ToLowerInvariant() : null;

    // «alta», «media» o «baja» del analizador; sin el dato (análisis anteriores al 10-11-2026) no se sabe.
    private static VideoPossessionConfidence? Confidence(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "alta" or "high" => VideoPossessionConfidence.High,
        "media" or "medium" => VideoPossessionConfidence.Medium,
        "baja" or "low" => VideoPossessionConfidence.Low,
        _ => null,
    };

    private sealed class FileDto
    {
        public List<TeamDto>? Equipos { get; set; }
        public List<PlayerDto>? Jugadores { get; set; }
        public bool? Identificados { get; set; }
        public QualityDto? Calidad { get; set; }
    }

    private sealed class QualityDto
    {
        public Dictionary<string, decimal>? SinIdentificarS { get; set; }
        public BallInPlayDto? BalonEnJuego { get; set; }
    }

    private sealed class BallInPlayDto
    {
        public decimal? EnJuegoPct { get; set; }
        public decimal? VistoPct { get; set; }
        public decimal? TrayectoriaPct { get; set; }
    }

    private sealed class TeamDto
    {
        public int Id { get; set; } = -1;
        public string? Lado { get; set; }
        public string? Color { get; set; }
        public TeamStatsDto? TeamStats { get; set; }
        public TeamMomentsDto? Momentos { get; set; }
    }

    private sealed class TeamMomentsDto
    {
        public List<decimal?>? Shots { get; set; }
        public List<decimal?>? ShotsOnTarget { get; set; }
        public List<decimal?>? Goals { get; set; }
        public List<decimal?>? Corners { get; set; }
        public List<decimal?>? ThrowIns { get; set; }
        public List<decimal?>? GoalKicks { get; set; }
        public List<decimal?>? Fouls { get; set; }
        public List<decimal?>? Offsides { get; set; }
    }

    private sealed class TeamStatsDto
    {
        public int? PossessionPct { get; set; }
        public string? PossessionConfidence { get; set; }
        public decimal? PossessionBallPct { get; set; }
        public int? CornersFor { get; set; }
        public int? ShotsFor { get; set; }
        public int? ShotsOnTargetFor { get; set; }
        public int? ThrowInsFor { get; set; }
        public int? GoalKicksFor { get; set; }
        public int? GoalsFor { get; set; }
        public int? FoulsCommitted { get; set; }
        public int? OffsidesFor { get; set; }
    }

    private sealed class PlayerDto
    {
        public int Tracklet { get; set; } = -1;
        public int? Equipo { get; set; }
        public bool Portero { get; set; }
        public string? Recorte { get; set; }
        [JsonPropertyName("dorsal_llm")]
        public int? DorsalLlm { get; set; }
        public int? Dorsal { get; set; }
        public string? NombreActa { get; set; }
        public decimal? ConfianzaDorsal { get; set; }
        public int? Tramos { get; set; }
        public int? MinutosALaVista { get; set; }
        public string? Desde { get; set; }
        public string? Hasta { get; set; }
        public int? DistanciaM { get; set; }
        public ActionsDto? Propuesta { get; set; }
        public PlayerMomentsDto? Momentos { get; set; }
    }

    private sealed class PlayerMomentsDto
    {
        public List<decimal?>? Shots { get; set; }
        public List<decimal?>? ShotsOnTarget { get; set; }
        public List<decimal?>? Goals { get; set; }
        public List<decimal?>? Saves { get; set; }
        public List<decimal?>? Recoveries { get; set; }
        public List<decimal?>? BallLosses { get; set; }
        public List<decimal?>? Passes { get; set; }
        public List<decimal?>? PassesFailed { get; set; }
        public List<decimal?>? Fouls { get; set; }
        public List<decimal?>? FoulsReceived { get; set; }
        public List<decimal?>? Offsides { get; set; }
        public List<decimal?>? Distributions { get; set; }
    }

    private sealed class ActionsDto
    {
        public int? Shots { get; set; }
        public int? ShotsOnTarget { get; set; }
        public int? Goals { get; set; }
        public int? Saves { get; set; }
        public int? Recoveries { get; set; }
        public int? BallLosses { get; set; }
        public int? Passes { get; set; }
        public int? PassesFailed { get; set; }
        public int? Touches { get; set; }
        public int? Fouls { get; set; }
        public int? FoulsReceived { get; set; }
        public int? Offsides { get; set; }
        public int? Distributions { get; set; }
    }
}
