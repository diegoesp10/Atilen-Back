using Atilen.Application.Abstractions.Videos;
using Atilen.Application.Videos.Analysis;

namespace Atilen.Application.Tests.VideoAnalysis;

internal static class VideoAnalysisSamples
{
    // Como lo escribe el analizador: datos de equipo desde los dos lados y una línea por jugador seguido.
    public const string Proposal = """
        {
          "version": 1,
          "equipos": [
            { "id": 0, "nombre": "CD Vallobín", "color": "#5A5A57",
              "teamStats": { "possessionPct": 38, "possessionConfidence": "media", "possessionBallPct": 48.2, "cornersFor": 3, "cornersAgainst": 1, "shotsFor": 4, "shotsAgainst": 9, "shotsOnTargetFor": 2,
                             "shotsOnTargetAgainst": 5, "throwInsFor": 11, "throwInsAgainst": 14, "goalKicksFor": 6, "goalsFor": 1, "goalsAgainst": 2,
                             "goalsCandidatesFor": 2, "offsidesFor": null, "foulsCommitted": null, "notes": "Propuesta automática del vídeo" } },
            { "id": 1, "nombre": "Rival", "color": "#9c8e8d",
              "teamStats": { "possessionPct": 62, "possessionConfidence": "media", "possessionBallPct": 48.2, "cornersFor": 1, "cornersAgainst": 3, "shotsFor": 9, "shotsAgainst": 4, "shotsOnTargetFor": 5,
                             "shotsOnTargetAgainst": 2, "throwInsFor": 14, "throwInsAgainst": 11, "goalKicksFor": 4, "goalsFor": 2, "goalsAgainst": 1,
                             "goalsCandidatesFor": 2, "offsidesFor": null, "foulsCommitted": null, "notes": "Propuesta automática del vídeo" } }
          ],
          "jugadores": [
            { "tracklet": 696, "equipo": 0, "portero": false, "recorte": "recortes\\tracklet-696.jpg", "dorsal_llm": null, "minutosALaVista": 14,
              "desde": "21:02", "hasta": "35:10", "distanciaM": 950,
              "propuesta": { "shots": 3, "shotsOnTarget": 2, "goals": 1, "saves": 0, "recoveries": 4, "ballLosses": 5, "passes": 18, "passesFailed": 5, "touches": 31 } },
            { "tracklet": 781, "equipo": 0, "portero": false, "recorte": "recortes\\tracklet-781.jpg", "dorsal_llm": null, "minutosALaVista": 6,
              "desde": "36:00", "hasta": "42:00", "distanciaM": 410,
              "propuesta": { "shots": 1, "shotsOnTarget": 0, "goals": 0, "saves": 0, "recoveries": 2, "ballLosses": 1, "passes": 7, "passesFailed": 1, "touches": 12 } },
            { "tracklet": 12, "equipo": 1, "portero": true, "recorte": "recortes\\tracklet-12.jpg", "dorsal_llm": 7, "minutosALaVista": 20,
              "desde": "20:00", "hasta": "40:00", "distanciaM": 300,
              "propuesta": { "shots": 0, "shotsOnTarget": 0, "goals": 0, "saves": 2, "recoveries": 0, "ballLosses": 0, "passes": 4, "passesFailed": 2, "touches": 9 } }
          ],
          "nuestroEquipo": null
        }
        """;

    public const string Analysis = """
        {
          "version": "0.1.0",
          "video": { "ruta": "partido.mp4", "ancho": 1920, "alto": 1080, "fps": 50.0, "duracion_s": 5782.0, "tramo_inicio_s": 1200.0, "tramo_fin_s": 1500.0 },
          "parametros": { "fps_muestreo": 5.0, "device": "cuda", "camara": "movil",
                          "modelos": { "jugadores": "football-player-detection.pt", "balon": "afinados/balon.pt", "campo": "football-pitch-detection.pt" },
                          "campo_m": [100.0, 62.0] },
          "recuento": { "fotogramas": 1500, "con_balon": 290, "pct_con_balon": 19.3, "pct_calibrados": 67.1, "tracklets": 61 }
        }
        """;

    public static VideoAnalysisRun Run() => new(
        "analysis/abc", "Ojeador", "0.1.0", [new VideoAnalysisModel("balon", "afinados/balon.pt")],
        System.Text.Json.JsonSerializer.Serialize(System.Text.Json.JsonDocument.Parse(Proposal).RootElement),
        1500, 19.3m, 67.1m, 300, 98.5m, 62m,
        new Dictionary<int, byte[]> { [696] = [0xFF, 0xD8, 0xFF, 0xD9], [781] = [0xFF, 0xD8, 0xFF, 0xD9] });

    // Lo que devuelve el trabajador de análisis por /media/analyzer al terminar.
    public static AnalyzerResult Result(Guid? jobRunId) => new(
        jobRunId, "analysis/abc", "Ojeador", "0.1.0",
        [new VideoAnalysisModel("balon", "RF-DETR Medium", "rfdetr-balon-20261117-v2", "PyTorch", "7ac16f16"), new VideoAnalysisModel("campo", "RF-DETR Keypoint")],
        Run().ProposalJson, 1500, 19.3m, 67.1m, 300, 98.5m, 62m, null,
        [new AnalyzerCrop(696, [0xFF, 0xD8, 0xFF, 0xD9]), new AnalyzerCrop(781, [0xFF, 0xD8, 0xFF, 0xD9])]);
}
