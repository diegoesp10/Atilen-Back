using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;

namespace Atilen.Domain.Federations;

// El correo de una federación de fútbol: la nacional (RFEF), sin comunidad, o la de una comunidad autónoma. Adonde la app
// manda los cambios de horario acordados de sus ligas y lo que ven los equipos de su federación. Lo pone el administrador;
// sin correo, los clubes imprimen el acuerdo y lo presentan ellos.
public sealed class FederationContact : AggregateRoot
{
    public const int MaxEmailLength = 256;
    public const int MaxNameLength = 120;
    public const string NationalName = "Federación Nacional (RFEF)";

    // null: la Federación Nacional.
    public Community? Community { get; private set; }
    public bool IsNational => Community is null;

    // A quién va dirigido el correo («Comité de Competición de la RFFPA»); sin nombre, «la federación».
    public string? Name { get; private set; }
    public string Email { get; private set; } = string.Empty;
    public DateTimeOffset UpdatedAt { get; private set; }

    private FederationContact() { }

    public static FederationContact Create(Community? community, string email, string? name, DateTimeOffset now)
    {
        if (community is { } c && !Communities.IsDefined(c))
            throw new DomainException(ErrorCode.FederationCommunityNotFound);
        var contact = new FederationContact { Id = NewId(), Community = community };
        contact.Update(email, name, now);
        return contact;
    }

    public void Update(string email, string? name, DateTimeOffset now)
    {
        Email = Guard.NotEmpty(email, "correo", MaxEmailLength);
        Name = string.IsNullOrWhiteSpace(name) ? null : Guard.NotEmpty(name, "nombre", MaxNameLength);
        UpdatedAt = now;
    }

    public static string FederationName(Community? community) => community is { } c ? Communities.NameOf(c) : NationalName;
}

public interface IFederationContactStore
{
    // null: la Federación Nacional.
    Task<FederationContact?> GetAsync(Community? community, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<FederationContact>> GetAllAsync(CancellationToken cancellationToken = default);
    void Add(FederationContact contact);
    void Remove(FederationContact contact);
}
