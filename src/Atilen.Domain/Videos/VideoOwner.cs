using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;

namespace Atilen.Domain.Videos;

internal static class VideoOwner
{
    public static void EnsureValid(Guid? coachId, Guid? clubId)
    {
        if ((coachId is null) == (clubId is null) || coachId == Guid.Empty || clubId == Guid.Empty)
            throw new DomainException(ErrorCode.VideoManagerRequired);
    }
}
