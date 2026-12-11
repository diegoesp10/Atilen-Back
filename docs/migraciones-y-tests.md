# Migraciones y tests

Hay dos contextos con sus migraciones: `AppDbContext` (la base de cada entorno) y `RealDataDbContext` (la de datos
reales). Al arrancar, la API aplica primero las de la base real y después las del entorno.

```bash
dotnet ef migrations add NombreDeLaMigracion --project src/Atilen.Infrastructure --startup-project src/Atilen.Api --context AppDbContext --output-dir Persistence/Migrations
dotnet ef migrations add NombreDeLaMigracion --project src/Atilen.Infrastructure --startup-project src/Atilen.Api --context RealDataDbContext --output-dir Persistence/RealDataMigrations
```

```bash
dotnet test                       # tests/Atilen.Domain.Tests, tests/Atilen.Application.Tests y tests/Atilen.Api.Tests
```

GitHub Actions pasa los mismos tests en cada push y en cada pull request (`.github/workflows/tests.yml`: restaurar,
compilar en Release y `dotnet test`), con un SQL Server en un contenedor para `tests/Atilen.Api.Tests`, la API de verdad
probada con cuentas de otro club (ver [*Aislamiento entre clubes*](aislamiento-entre-clubes.md)). Esas pruebas
(`[SqlServerFact]`) usan el contenedor por `TT_TEST_SQL` o, en local, el SQL Server del equipo con
`TT_RUN_LOCAL_SQL_TESTS=1`. Los demás tests de SQL Server (`[LocalSqlFact]`, con la seguridad de Windows) se quedan
omitidos en la CI, como en cualquier máquina sin esa variable; si algo falla, los resultados `.trx` quedan como
artefacto de la ejecución. Las de las
copias de seguridad (`tests/Atilen.Application.Tests/Backups`) prueban el cifrado, la retención y las reglas del
bucket, el archivo de ficheros y la configuración; `BackupSqlTests`, con SQL Server local, el ciclo entero en una base
y unas carpetas solo suyas (da permiso a la cuenta de servicio de SQL Server en la carpeta temporal con `icacls`).

**Bases de las pruebas.** Toda prueba que necesita SQL Server crea sus bases con `tests/Atilen.Testing`, el proyecto
común de los dos proyectos de pruebas (no tiene pruebas propias):

- `TestDatabase.CreateAsync("ParaQué")` (o `CreateRealDataAsync`, para la de datos reales) crea la base con sus
  migraciones y la borra al liberarla con `await using`. Si las migraciones fallan a medias, la borra antes de que el
  error llegue a la prueba.
- Las que crean la base por su cuenta (`BackupSqlTests` y la API de `Atilen.Api.Tests`) toman el nombre de
  `TestSql.NewName` y la borran con `TestSql.DropAsync`.
- Todas se llaman `Atilen_Test_<proceso>_<para qué>_<id>`. Si una ejecución se corta (se cierra a medias, se para la
  depuración) y deja alguna, la primera prueba de la siguiente borra las de procesos que ya no existen, sin tocar las de
  otra ejecución en marcha.
- Sin SQL Server para las pruebas (ni `TT_TEST_SQL` ni `TT_RUN_LOCAL_SQL_TESTS=1`) no se crea ninguna: `ApiHost` ni
  siquiera arranca la API.

Nunca una cadena de conexión escrita en la prueba ni una base con otro nombre: el 11-12-2026 quedaban ocho en el SQL
Server del equipo. Para ver si queda alguna:
`sqlcmd -S localhost -E -C -Q "SELECT name FROM sys.databases WHERE name LIKE 'Atilen[_]Test[_]%'"`.

**Versiones de los paquetes**: todas en `Directory.Packages.props` (gestión central de NuGet) y fijas; los `.csproj`
solo dicen qué paquete usan, sin versión. Los de .NET 10 comparten `DotNetPackagesVersion`. Nada de versiones flotantes
(«10.0.*»): el día que Microsoft publica la versión nueva (el segundo martes de cada mes) la sube a trozos, y la
restauración mezclaba versiones y fallaba (pasó el 08-12-2026 en GitHub). Para subir de versión, se cambia ahí y se pasan
las pruebas. Los Dockerfiles copian `Directory.Packages.props` antes de restaurar, y la caché de NuGet de GitHub Actions
depende de él.

(`dotnet-ef` está como herramienta local: `dotnet tool restore` si hace falta.) Con la API en ejecución desde Visual
Studio los DLL de su `bin` quedan bloqueados: los dos contextos tienen fábrica de diseño (`AppDbContextFactory`,
`RealDataDbContextFactory`), así que la migración se puede generar con
`--startup-project src/Atilen.Infrastructure` sin compilar la API ni parar el depurador (la cadena sale de
`ConnectionStrings__Default` / `ConnectionStrings__RealData` o, sin ellas, de las bases locales de desarrollo).

**El esquema de Identity** depende de `IdentityOptions.Stores.SchemaVersion` (la versión 3 trae `AspNetUserPasskeys`),
que Identity lee del contenedor de la aplicación al montar el modelo. Los `AppDbContext` creados sin él (las pruebas,
`AppDbContextFactory`) usan las mismas opciones a través de `Persistence/IdentitySchema.cs` (`OnConfiguring`); si no, su
modelo saldría sin la tabla de las passkeys y la siguiente migración la quitaría. Al pasar a la versión 3, Identity
también acorta columnas de los tokens y los inicios de sesión externos: `IdentityColumnsConfiguration` las deja como
estaban (las de los tokens son clave primaria).

Las migraciones son de SQL Server (`InitialCreate` recrea todo el esquema desde cero). Las dos `SimpleRecovery` pasan
cada base a recuperación SIMPLE y recogen una vez su registro (ver [*Copias de seguridad*](copias-de-seguridad.md#modo-de-recuperación)):
`ALTER DATABASE` no admite transacción, así que van con `suppressTransaction`. Para empezar de cero basta con
borrar la base de datos: al arrancar se vuelve a crear, migrar y sincronizar. Los tests del analizador de vídeo van
aparte, con Python: `uv run pytest` en `src/Atilen.Analisis`.

**Manual de uso en PDF.** `python scripts/manual-pdf/build.py` genera el PDF compacto del manual a partir de su
exportación HTML de Claude Docs (`scripts/manual-pdf/manual.html`, que hay que volver a exportar al cambiar el
documento): lo imprime Google Chrome sin ventana y lo deja en la carpeta que contiene el repositorio
(`Manual de uso de Atilen.pdf`). Admite otra entrada, otra salida y `--tamano` (9,5 pt por defecto).
