# Copias de seguridad

La API hace cada pocas horas una copia completa de lo que no se puede volver a sacar de ningún sitio y, cada semana,
comprueba que la última se puede restaurar. Todo está en `src/Atilen.Infrastructure/Backups/` y la configuración, en la
sección `Backup` de `appsettings.{Entorno}.json` (secretos por `.env`, nunca en el repositorio).

## Qué entra

- **La base del entorno** (`ConnectionStrings:Default`) y, con `Backup:IncludeRealData` (piloto y publicación), **la de
  datos reales** (`ConnectionStrings:RealData`): `BACKUP DATABASE … WITH COPY_ONLY, CHECKSUM`. COPY_ONLY no se mete en la
  cadena de copias que pudiera llevar quien administre el servidor; CHECKSUM comprueba cada página al copiarla.
- **Los ficheros** de `Backup:Files` (`data`: escudos, fotos, partes médicos, titulaciones, correos de prueba…) menos los
  de `Backup:ExcludeFiles` (`data/videos`, la carpeta de trabajo de la compresión: los vídeos están en R2), y **las
  claves de Data Protection** (`DataProtection:KeysDirectory`), en un `.tar` con una etiqueta por carpeta (`data/…`,
  `claves/…`) para devolver cada fichero a su carpeta aunque cambie de ruta.
- **Los vídeos no**: ya están en R2, fuera del servidor, y son mucho más grandes. Un vídeo borrado por error no se
  recupera con la copia.

## Cómo se hace

`BackupRunner`, una vez por ejecución del trabajo `backup` (cada `Backup:IntervalHours`, 6 h):

1. SQL Server escribe el `.bak` de cada base en la **raíz** de la carpeta de las copias (`Backup:SqlDirectory`, su ruta;
   la API la ve en `Backup:WorkDirectory`). Solo en la raíz: en Docker, SQL Server es otro usuario en otro contenedor y
   la API no le crea subcarpetas.
2. La API cuenta las filas de cada tabla (las que dice `sys.partitions`, sin recorrerlas) y la última migración
   aplicada, y comprime (gzip) y cifra cada archivo en `copias/<fecha>/` (`BackupCipher`).
3. Escribe el **índice**, `manifiesto.json` (sin cifrar y sin datos personales): versión, entorno, fecha, la huella de la
   clave con la que se cifró (nunca la clave), el SQL Server y, por cada archivo, su tamaño, su huella SHA-256 y, en las
   bases, las filas por tabla y la última migración.
4. Lo sube al almacén y **el índice el último**: una copia sin índice no terminó y nunca se lista ni se restaura.
5. Borra lo de la carpeta, salga bien o mal. En el almacén de carpeta borra además las copias caducadas; en R2 lo
   hacen las reglas del bucket.

Si falla se reintenta a la hora (no a las 6 h) y se avisa por correo (abajo).

### Cifrado

Cada archivo se comprime y se cifra con **AES-256-CBC** y lo cifrado se firma con **HMAC-SHA256** (cifrar y luego
firmar), con dos claves sacadas por **HKDF-SHA256** de la clave de las copias y una **sal nueva en cada archivo**.
Formato: `ATCOPIA1` | sal (16) | IV (16) | firma (32) | datos cifrados. Al descifrar se comprueba la firma del archivo
entero, en tiempo constante, **antes** de descifrar nada: uno dañado, cortado o cifrado con otra clave no se lee a
medias. Solo la librería de .NET, sin dependencias.

La clave (`Backup:EncryptionKey`, `TT_BACKUP_KEY`) son 32 bytes en base64 (`scripts/New-BackupKey.ps1`; piloto,
desarrollo y datos falsos la generan solos en su `.env`). **Sin ella no se puede leer ninguna copia**: hay que guardarla
también fuera del servidor, en el gestor de contraseñas. Si se cambia, las copias anteriores siguen necesitando la vieja
(el índice dice con cuál se cifró cada una).

## Dónde se guardan y cuánto

`Backup:Store:Provider`:

- **`r2`**: el bucket **`atilen-copias`** de Cloudflare R2, creado con la jurisdicción de la UE, con su propio token
  («Object Read & Write» limitado a ese bucket, distinto del de los vídeos; `TT_BACKUP_R2_*`). **Publicación solo
  arranca con este.**
- **`folder`**: otra carpeta (`/backups/almacen` en Docker). Sirve contra un borrado o una base dañada, no contra perder
  el equipo: el resumen de cada copia lo recuerda. Es lo que usa el piloto mientras no tenga token de R2.

Cada copia va en `<clase>/<entorno>/<aaaa-MM-dd_HHmmssZ>/` y su clase dice cuánto se guarda (`BackupRetention`), sin
guardar ninguna dos veces:

| Clase | Cuál | Se guarda |
|---|---|---|
| `mensuales/` | la primera de cada mes (en hora de España) | 400 días (13 meses) |
| `semanales/` | la primera de cada semana, si no es mensual | 56 días (8 semanas) |
| `recientes/` | el resto | 7 días |

Las reglas del bucket (`infra/r2/atilen-copias.lifecycle.json`, que aplica `infra/r2/Set-R2Lifecycle.ps1 -Bucket
atilen-copias`) borran cada clase a su plazo y las subidas a medias al día siguiente; `BackupRetentionTests` comprueba
que dicen lo mismo que la app. Por eso `Backup:Store:R2:Prefix` tiene que ir vacío. La clave de las copias no necesita
poder borrar nada. Conviene activar además el **bloqueo de objetos** del bucket (R2 > bucket > Settings > Bucket lock)
con 7 días en `recientes/`, para que ni con la clave robada se puedan borrar las copias recientes.

## La prueba de restauración

El trabajo `backup-restore-test` (`Backup:RestoreTest`: los domingos a las 5:00, hora de España) hace con la **última
copia del almacén** —la que se usaría si se perdiera el servidor— lo mismo que una restauración de verdad:

1. Baja el índice y los archivos, comprueba la huella SHA-256 de cada uno y que se cifraron con la clave de esta
   instalación.
2. Restaura cada base en `<base>_PruebaCopia` (`RESTORE … WITH CHECKSUM`) y pasa `DBCC CHECKDB`.
3. La compara con su índice: las mismas tablas, la misma última migración y ninguna tabla que tuviera 10 filas o más
   llega vacía (las de pocas filas, como la cola de correos, pueden cambiar mientras se hace la copia).
4. Descifra el archivo de ficheros y cuenta que trae los que dice el índice, byte a byte.
5. Borra la base de prueba y lo bajado, salga bien o mal.

## Avisos y estado

- Cada ejecución queda en **/jobs** con su resumen («Copia semanal: 2 bases (…); 1.234 ficheros (…); 95 MB cifrado en
  Cloudflare R2…») y lo que va haciendo se ve en directo. Un fichero que no se pudo leer (lo estaba escribiendo otro
  proceso) no para la copia: la deja como parcial con el aviso.
- Si una copia o su prueba fallan, correo a `Alerts:Email` (`TT_ALERT_EMAIL`), el aviso de todos los trabajos con su
  texto propio (lo que supone quedarse sin copia): el primer fallo tras uno correcto avisa en el momento y, mientras
  siga fallando, uno al día como mucho (ver [*Trabajos*](trabajos.md)). Su muestra está en la administración, *Correo*.
- **`/api/health`** dice `Degraded` (sin dejar de responder 200: el contenedor sigue sano) si no hay copia correcta en
  dos intervalos y una hora, o si la última prueba falló, lleva más de 8 días sin hacerse o no se ha hecho nunca con
  copias de hace más de 8 días. Es lo que debe vigilar un monitor externo.

## Restaurar

Con la línea de órdenes de la API (`BackupCommandLine`), que usa la configuración del entorno sin arrancar la web. En
Docker, dentro del contenedor de la API:

```powershell
docker exec atilen-api-pilot dotnet Atilen.Api.dll copias listar
```

```powershell
docker exec atilen-api-pilot dotnet Atilen.Api.dll copias probar
```

```powershell
docker exec atilen-api-pilot dotnet Atilen.Api.dll copias restaurar --copia ultima --como atilen_Piloto_Revisar
```

- `listar [--entorno <nombre>]`: las copias guardadas, de la más antigua a la más reciente.
- `probar`: la prueba de restauración, ahora.
- `restaurar --copia <fecha|ultima>`: la fecha vale con el principio (`2026-12-13_03`). Con **`--como <base>`**, la base
  de la app se restaura al lado con ese nombre, para mirar o sacar datos, sin tocar la de verdad. Sin `--como`, cada
  base vuelve a la suya: si existe hace falta **`--sobrescribir`**, que la pone fuera de línea mientras se restaura (la
  API y el servicio de vídeo pierden la conexión) y conserva sus archivos. **`--ficheros`** devuelve también escudos,
  fotos, documentos y claves a sus carpetas. `--entorno` toma las copias de otro entorno (cada base va a la del mismo
  tipo de este).

Para recuperar el servicio entero: parar el servicio de vídeo (`docker stop atilen-videos-<entorno>`), restaurar con
`--sobrescribir --ficheros` y reiniciar la API y el vídeo (`docker restart`), que así no guardan nada en memoria de
antes. En un servidor nuevo, si el login de la app no es `sa`, enlazar después su usuario: `ALTER USER [atilen_app] WITH
LOGIN = [atilen_app]` en cada base.

## Por entorno y Docker

| Entorno | Copias | Bases | Almacén |
|---|---|---|---|
| Production | siempre (no arranca sin ellas) | la suya y la de datos reales | R2 `atilen-copias` |
| Pilot | siempre | la suya y la de datos reales | R2 con `TT_BACKUP_R2_*`; si no, `/backups/almacen` |
| Development, FakeDatos | con `TT_BACKUP_ENABLED=true` en su `.env` (Development solo con `-Database Local`) | la suya | igual que el piloto |

`Start-Docker.ps1` añade `compose.backups.yaml`, que monta en `/backups` de la API la carpeta del equipo
(`TT_BACKUP_DIRECTORY`; por defecto `C:\AtilenCopias\<Entorno>`), le da permiso a la cuenta de servicio del SQL Server de
Windows (`NT SERVICE\MSSQLSERVER`) y pasa la clave, el almacén y el correo de aviso. En publicación con el perfil
`database`, el SQL Server del contenedor ve la misma carpeta en `/var/opt/mssql/backup` (`compose.production.yaml`); con
uno externo, la ruta que tenga allí va en `TT_BACKUP_SQL_DIRECTORY`.

El login de SQL necesita poder copiar sus bases (lo puede `db_owner`) y, para la prueba, crear bases (`CREATE ANY
DATABASE`, en `scripts/local-sql-login.sql`). Para no dárselo al de la app, `ConnectionStrings:Backup` admite un login
aparte que solo se usa para las copias.

## Modo de recuperación

Las dos bases están en recuperación **SIMPLE** (migraciones `SimpleRecovery`, `Persistence/DatabaseRecovery.cs`): lo que
se puede recuperar lo dan estas copias completas, no las del registro de transacciones, que no se hacen. Con FULL y sin
copias del registro, este crecía sin parar (la base de datos falsos llegó a 7 GB de registro para 330 MB de datos). Lo
más que se perdería son las horas desde la última copia (6 como mucho).
