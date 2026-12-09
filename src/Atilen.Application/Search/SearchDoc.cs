namespace Atilen.Application.Search;

internal sealed class SearchDoc
{
    // Peso de cada campo: el nombre manda; los demás (liga, equipo del jugador, dorsal) solo ayudan a afinar.
    public static readonly double[] FieldWeights = [1.0, 0.55, 0.3];

    public required string Type { get; init; }
    public required Guid Id { get; init; }
    public required string Title { get; init; }
    public string? Subtitle { get; init; }
    public required string Link { get; init; }
    public string? ImageUrl { get; init; }
    public string ImageKind { get; init; } = "none";
    public string? SecondaryImageUrl { get; init; }
    public string? Meta { get; init; }
    public DateTimeOffset? Date { get; init; }
    public IReadOnlyList<string> Badges { get; init; } = [];
    public DateTimeOffset? VerifiedAt { get; init; }
    public double Prior { get; init; }
    public required string NormalizedTitle { get; init; }
    // Palabras por campo. En los partidos, 0 = local y 1 = visitante (los dos con el peso del nombre) y 2 = la liga.
    public required string[][] Fields { get; init; }
    public Guid? TeamId { get; init; }
    public Guid? AwayTeamId { get; init; }
    public Guid? RestrictedToSquadId { get; init; }
    public Guid? RosterEntryId { get; init; }
}
