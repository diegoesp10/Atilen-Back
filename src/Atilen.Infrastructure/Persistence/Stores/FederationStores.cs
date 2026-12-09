using Atilen.Domain.Federations;
using Microsoft.EntityFrameworkCore;

namespace Atilen.Infrastructure.Persistence.Stores;

internal sealed class FederationContactStore(AppDbContext db) : IFederationContactStore
{
    private DbSet<FederationContact> Contacts => db.Set<FederationContact>();

    public Task<FederationContact?> GetAsync(Community? community, CancellationToken cancellationToken = default) =>
        community is { } c
            ? Contacts.FirstOrDefaultAsync(x => x.Community == c, cancellationToken)
            : Contacts.FirstOrDefaultAsync(x => x.Community == null, cancellationToken);

    public async Task<IReadOnlyList<FederationContact>> GetAllAsync(CancellationToken cancellationToken = default) =>
        await Contacts.ToListAsync(cancellationToken);

    public void Add(FederationContact contact) => Contacts.Add(contact);

    public void Remove(FederationContact contact) => Contacts.Remove(contact);
}
