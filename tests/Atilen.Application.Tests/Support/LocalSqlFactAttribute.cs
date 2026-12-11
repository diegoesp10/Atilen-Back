namespace Atilen.Application.Tests.Support;

// Las pruebas contra el SQL Server del equipo, con la seguridad de Windows: en la CI se saltan. Cada una crea sus bases
// con TestDatabase y las borra al acabar.
public sealed class LocalSqlFactAttribute : FactAttribute
{
    public LocalSqlFactAttribute()
    {
        if (!TestSql.LocalEnabled)
            Skip = "Requiere SQL Server local. Ejecutar con TT_RUN_LOCAL_SQL_TESTS=1; crea y elimina sus propias bases temporales.";
    }
}
