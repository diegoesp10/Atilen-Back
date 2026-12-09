namespace Atilen.Infrastructure.RealData;

internal sealed record RealDataTableChanges(string Table, int Inserted, int Updated, int Deleted)
{
    public int Total => Inserted + Updated + Deleted;
}
