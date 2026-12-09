using Atilen.Domain.Moderation;

namespace Atilen.Application.Moderation;

internal static class ForbiddenWordList
{
    public static async Task<ForbiddenWordsDto> LoadAsync(IForbiddenWordStore words, CancellationToken cancellationToken)
    {
        var all = await words.GetAllAsync(cancellationToken);
        return new ForbiddenWordsDto(all.Count, all.Select(w => new ForbiddenWordDto(w.Term, w.Kind, w.CreatedAt)).ToList());
    }
}
