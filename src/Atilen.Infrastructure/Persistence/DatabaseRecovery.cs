namespace Atilen.Infrastructure.Persistence;

// Modo de recuperación de las dos bases (la del entorno y la de datos reales): SIMPLE. Lo que se puede recuperar lo dan
// las copias de seguridad completas de cada pocas horas (docs/copias-de-seguridad.md), no las del registro de
// transacciones, que no se hacen. Con FULL y sin copias del registro, este crece sin parar hasta llenar el disco (la base
// de datos falsos llegó a 7 GB de registro para 330 MB de datos). Al pasar a SIMPLE se recoge una vez el registro.
// ALTER DATABASE no admite transacción: las migraciones lo ejecutan con suppressTransaction.
internal static class DatabaseRecovery
{
    public const string ToSimple = """
        IF (SELECT recovery_model_desc FROM sys.databases WHERE database_id = DB_ID()) <> N'SIMPLE'
        BEGIN
            ALTER DATABASE CURRENT SET RECOVERY SIMPLE;
            CHECKPOINT;
            DECLARE @shrink nvarchar(200) = N'DBCC SHRINKFILE ('
                + CAST((SELECT TOP (1) file_id FROM sys.database_files WHERE type = 1) AS nvarchar(10)) + N', 64) WITH NO_INFOMSGS;';
            EXEC (@shrink);
        END
        """;

    public const string ToFull = "ALTER DATABASE CURRENT SET RECOVERY FULL;";
}
