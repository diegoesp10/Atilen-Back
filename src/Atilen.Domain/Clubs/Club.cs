using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Federations;
using Atilen.Domain.Licensing;

namespace Atilen.Domain.Clubs;

public sealed class Club : AggregateRoot
{
    private readonly List<ClubTeam> _teams = [];

    public Guid UserId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string NormalizedName { get; private set; } = string.Empty;
    public DateTimeOffset RegisteredAt { get; private set; }

    // La cuenta está verificada: el club ha aceptado el correo que le llega al darse de alta (o el que pide después desde su
    // cuenta). Sale con una insignia junto a su nombre y al de sus equipos.
    public DateTimeOffset? VerifiedAt { get; private set; }
    public bool IsVerified => VerifiedAt is not null;

    // Precios generales de los pases de sus partidos (acta interna y vídeo); cada partido puede tener el suyo.
    public int SheetPassPriceCents { get; private set; }
    public int VideoPassPriceCents { get; private set; }

    // La comunidad autónoma de su federación, si el club la ha elegido; sin ella se saca de la provincia o la liga de sus
    // equipos (y, si no, Asturias).
    public Community? Community { get; private set; }

    // Su web y sus redes sociales, que salen en la ficha pública de sus equipos.
    public ClubSocialLinks SocialLinks { get; private set; } = ClubSocialLinks.Empty();

    public IReadOnlyCollection<ClubTeam> Teams => _teams.AsReadOnly();

    // La cuenta del club se dio de baja: la fila queda (de ella cuelgan su licencia, sus pagos, sus ventas de pases y sus
    // cobros, que hay que guardar), sin equipos, sin insignia y sin redes. Sus plantillas quedan cerradas (Squad.Close).
    public DateTimeOffset? ClosedAt { get; private set; }
    public bool IsClosed => ClosedAt is not null;

    private Club() { }

    public static Club Register(Guid userId, string name, DateTimeOffset now)
    {
        var trimmed = Guard.NotEmpty(name, "nombre", 120);

        return new Club
        {
            Id = NewId(),
            UserId = Guard.NotEmpty(userId, nameof(userId)),
            Name = trimmed,
            NormalizedName = NameNormalizer.Normalize(trimmed),
            RegisteredAt = now,
        };
    }

    public void UpdateProfile(string name)
    {
        var trimmed = Guard.NotEmpty(name, "nombre", 120);
        Name = trimmed;
        NormalizedName = NameNormalizer.Normalize(trimmed);
    }

    // Volver a aceptar el correo no cambia la fecha: la insignia dice desde cuándo.
    public void Verify(DateTimeOffset now) => VerifiedAt ??= now;

    // Sus equipos quedan libres: si el club vuelve con otra cuenta y los reclama, sus plantillas se reabren.
    public void Close(DateTimeOffset now)
    {
        _teams.Clear();
        VerifiedAt = null;
        SocialLinks = ClubSocialLinks.Empty();
        ClosedAt ??= now;
    }

    public void SetPassPrices(int sheetPriceCents, int videoPriceCents)
    {
        SheetPassPriceCents = Guard.InRange(sheetPriceCents, 0, Passes.MatchPass.MaxPriceCents, "precio del acta");
        VideoPassPriceCents = Guard.InRange(videoPriceCents, 0, Passes.MatchPass.MaxPriceCents, "precio del vídeo");
    }

    public void SetCommunity(Community? community)
    {
        if (community is { } c && !Communities.IsDefined(c))
            throw new DomainException(ErrorCode.FederationCommunityNotFound);
        Community = community;
    }

    public void SetSocialLinks(ClubSocialLinks links) => SocialLinks = links ?? ClubSocialLinks.Empty();

    public bool Manages(Guid teamId) => _teams.Any(t => t.TeamId == teamId);

    public ClubTeam Team(Guid teamId) =>
        _teams.FirstOrDefault(t => t.TeamId == teamId) ?? throw new DomainException(ErrorCode.ClubTeamNotInClub);

    // Ampliaciones del espacio de vídeo de todos sus equipos: las que paga la licencia del club.
    public int StoragePacks => _teams.Sum(t => t.StoragePacks);

    // Equipos que se pagan aparte de la licencia: todos menos el que lleva (AccountLicense.IncludedTeams).
    public int BilledTeams => AccountLicense.BilledTeamsOf(_teams.Count);

    // El club decide las ampliaciones de cada equipo; lo que se paga lo lleva la licencia (AccountLicense.ChangeStoragePacks).
    public void SetTeamStoragePacks(Guid teamId, int storagePacks) => Team(teamId).SetStoragePacks(storagePacks);

    // Una suscripción nueva sin las ampliaciones pagadas: los equipos se quedan con lo que incluye cada uno.
    public void ClearStoragePacks()
    {
        foreach (var team in _teams) team.SetStoragePacks(0);
    }

    public ClubTeam AddTeam(Guid teamId, DateTimeOffset now)
    {
        if (Manages(teamId))
            throw new DomainException(ErrorCode.ClubTeamAlreadyInClub);

        var team = ClubTeam.Create(Id, teamId, now);
        _teams.Add(team);
        return team;
    }

    // Con el equipo se van sus ampliaciones de espacio (la licencia deja de pagarlas en la renovación).
    public void RemoveTeam(Guid teamId)
    {
        var team = Team(teamId);
        if (_teams.Count == 1)
            throw new DomainException(ErrorCode.ClubLastTeam);

        _teams.Remove(team);
    }
}

public sealed class ClubTeam : Entity
{
    public Guid ClubId { get; private set; }
    public Guid TeamId { get; private set; }
    public DateTimeOffset AddedAt { get; private set; }

    // Ampliaciones del espacio de vídeo de este equipo, aparte de lo que incluye cada equipo (LicensingSettings).
    public int StoragePacks { get; private set; }

    private ClubTeam() { }

    internal void SetStoragePacks(int storagePacks) => StoragePacks = Guard.NotNegative(storagePacks, "ampliaciones de espacio");

    internal static ClubTeam Create(Guid clubId, Guid teamId, DateTimeOffset now) =>
        new()
        {
            Id = NewId(),
            ClubId = Guard.NotEmpty(clubId, nameof(clubId)),
            TeamId = Guard.NotEmpty(teamId, nameof(teamId)),
            AddedAt = now,
        };
}
