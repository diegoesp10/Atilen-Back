namespace Atilen.Api.Tests.Support;

public sealed class SqlServerFactAttribute : FactAttribute
{
    public SqlServerFactAttribute()
    {
        if (!TestSql.Available)
            Skip = "Requiere SQL Server: TT_RUN_LOCAL_SQL_TESTS=1 (el del equipo, con la seguridad de Windows) o TT_TEST_SQL (cadena de conexión sin base).";
    }
}
