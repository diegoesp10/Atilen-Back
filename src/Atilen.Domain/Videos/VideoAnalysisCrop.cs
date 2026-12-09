using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;

namespace Atilen.Domain.Videos;

// El mejor recorte de cada jugador seguido, para que el cuerpo técnico lo reconozca y lo asigne a una ficha. Se guardan
// en la base (son JPEG de un par de KB): así la API los sirve sin depender del disco del servicio de vídeo.
public sealed class VideoAnalysisCrop
{
    public Guid AnalysisId { get; private set; }
    public int Tracklet { get; private set; }
    public byte[] Content { get; private set; } = [];

    private VideoAnalysisCrop() { }

    public VideoAnalysisCrop(Guid analysisId, int tracklet, byte[] content)
    {
        AnalysisId = Guard.NotEmpty(analysisId, nameof(analysisId));
        Tracklet = Guard.NotNegative(tracklet, "jugador seguido");
        Content = content is { Length: > 0 } ? content : throw new DomainException(ErrorCode.FileEmpty);
    }
}
