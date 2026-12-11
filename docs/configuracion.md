# Configuración y secretos

## Dónde está la configuración de cada entorno

Cada entorno es un `ASPNETCORE_ENVIRONMENT` con su `src/Atilen.Api/appsettings.{Entorno}.json` encima de
`appsettings.json`, que tiene lo común y los valores de publicación (el servicio de vídeo tiene los suyos en
`src/Atilen.Videos`, con lo mismo que necesita: conexiones, JWT, límites de los vídeos y `VideoProcessing`; un
test comprueba que coinciden con los de la API en cada entorno; el trabajador de análisis, los suyos en
`src/Atilen.AnalysisWorker`, sin conexiones ni JWT). Cada fichero de entorno lleva solo lo que cambia, y
ninguno lleva secretos: esos van en los user-secrets (Visual Studio) o en los `.env.*` (Docker), que no se versionan.

| Entorno | Se arranca con | Lo que lo distingue | Secretos y lo propio de Docker |
|---|---|---|---|
| `Development` | Visual Studio (perfiles `http`/`https`) o `.\Start-Docker.ps1` | `appsettings.Development.json`: base `Atilen`, `/docs` abierto, sin MFA, sin bloqueo de cuenta por intentos fallidos, clave JWT de desarrollo y todos los trabajos por horario; puede descargar los datos reales | user-secrets; en Docker `compose.development.yaml` y `.env.development` (con `-Database Local` y sin `-WithJobs`, además `compose.nojobs.yaml`: trabajos solo a mano) |
| `FakeDatos` | Visual Studio (perfil `FakeDatos`) o `.\Start-Docker.ps1 -Environment FakeDatos` | `appsettings.FakeDatos.json`: como desarrollo (sin MFA ni bloqueo de cuenta) con la base `atilen_DatosFake` (clubes, plantillas y actas internas inventados); descarga los datos reales como los demás | user-secrets; en Docker `compose.fakedatos.yaml` y `.env.fakedatos` |
| `Pilot` | `.\Start-Docker.ps1 -Environment Pilot` | `appsettings.Pilot.json`: como publicación (MFA, sin `/docs`, todos los trabajos; puede descargar los datos reales), pasarela de licencias simulada y el limitador con la IP que manda el túnel | `compose.production.yaml`, `compose.pilot.yaml` y `.env.pilot` |
| `Production` | `.\Start-Docker.ps1 -Environment Production` | `appsettings.Production.json`: MFA del administrador, licencias con Stripe (`Licensing:Provider = stripe`: no arranca sin sus claves del modo real), pases solo gratis hasta conectar Stripe Connect (`Passes:SimulatedPayments = false`) y puede descargar los datos reales; el correo, por el SMTP de Zoho a todos como el piloto (desarrollo y datos falsos, solo a `@atilen.com`) | `compose.production.yaml` y `.env.production` (copia de `.env.example`) |

Lo que se cambia desde la administración se guarda en una base de datos: los precios y la prueba de las licencias, el
catálogo de cookies o las palabras prohibidas, en la de cada entorno; qué abarca la pasada automática de las ligas, en
la de datos reales (ver abajo). En el código, `IsLocalDevelopment()` (Development y FakeDatos) es lo que .NET solo
hace en Development: leer los user-secrets, publicar `/docs` sin contraseña y no redirigir a HTTPS.

**En qué entorno está la API que corre.** En Docker, el contenedor lleva el entorno en el nombre
(`atilen-api-development`, `-fakedatos`, `-pilot` o `-production`, y lo mismo `atilen-videos-*`; lo pone
cada `compose.{entorno}.yaml`), así que
lo dicen `docker ps`, Docker Desktop y el final de `Start-Docker.ps1`. Solo hay uno a la vez: cambiar de entorno
recrea el contenedor con el nombre nuevo, y el `Start-Docker.ps1` del frontal avisa si la API en marcha no es la del
entorno pedido (no la cambia sola, por si es el piloto). En Visual Studio es el perfil elegido (`http`/`https` →
Development, `FakeDatos` → FakeDatos). En los dos casos el log de arranque lo escribe: `Hosting environment: …`.

```powershell
docker ps --filter name=atilen-api --format "{{.Names}}"
```

## Datos reales compartidos

Lo público de las webs vive en una base propia, **`atilen_DatosReales`**, que comparten todos los entornos:
ámbitos, ligas, temporadas, equipos, partidos y resultados, campos, clasificaciones y plazas, la plantilla publicada,
los árbitros (designados y de cada partido), las actas oficiales con su cuerpo técnico, las sanciones del comité y las
lesiones que cuentan las crónicas, más el estado de sus descargas (registro y límites de peticiones, sesión de la
federación, cola de actas, ajustes de la pasada de las ligas, escudos descargados y lo ya mirado de sanciones y
crónicas). La lista está en `RealData/RealDataModel.cs`. Tiene su modelo y sus migraciones
(`RealDataDbContext`, `Persistence/RealDataMigrations`). La base de cada entorno se queda con lo de la app (usuarios,
clubes, licencias, plantillas y actas internas, lesiones, vídeos, notas a los árbitros…) y una **copia** de los datos
reales con los mismos Id.

- **Quién descarga.** Solo un proceso a la vez: el que tiene el bloqueo de la base real (`sp_getapplock` de sesión en
  `RealDataLease`). Todos los entornos pueden (`RealData:Ingest` en Development, FakeDatos, Pilot y Production), así
  que descarga el que esté en marcha; si hay varios, el primero que arrancó, y si se para, el bloqueo se suelta y lo
  coge otro en un minuto. Sus trabajos (datos de las ligas, actas, actas del fin de semana, árbitros, plazas, campos,
  sanciones del comité y crónicas) escriben
  directamente en la base real (`RealDataAmbient`), con su historial y sus llamadas; los límites de peticiones a las
  webs también están ahí, así que cambiar de entorno no los reinicia. Lo poco del entorno que una descarga necesita
  (qué equipos tienen plantilla, para pedir sus actas a la federación) lo lee por `IEnvironmentData`, de la base del
  entorno. `/jobs` dice qué entorno descarga; en los
  demás, lanzarlos avisa de que se hace desde ese entorno.
- **La copia.** Cada entorno tiene el trabajo «Datos reales» (`RealDataCopier`), cada `RealData:CopyMinutes` (5), al
  arrancar (a los 5 segundos) y en cuanto termina una descarga en ese proceso: trae lo nuevo en una sola transacción
  sobre una foto fija de la base real, sin peticiones a ninguna web. Un entorno parado no copia nada, claro: lo que se
  descargó mientras tanto le llega en cuanto arranca. Respeta lo de cada entorno: el escudo que sube un club, las medidas del
  campo que apunta (`Teams.Profile_Pitch*`; la base real tiene las columnas, siempre vacías), las fichas que
  gestiona el club (con su foto y si están ocultas) y lo que ya no está en la base real pero el entorno usa (un partido
  con acta interna, un árbitro con notas). Los escudos descargados se escriben en los ficheros de cada entorno. El
  copiador solo copia y dice qué tablas han cambiado (`RealDataCopy`); lo que depende de ellas lo lanza el trabajo
  (`RealDataCopyWorker`, con `RealDataCopyFollowUps`): sanciones del comité, `suspension-alerts`; lesiones de las
  crónicas, `injury-proposals`; actas oficiales, `official-sheet-alerts` (el aviso a los dos equipos de que ha llegado
  la de su partido); partidos, `match-reschedules` y pide `preview-accuracy`, así los aciertos de la previa siguen a cada
  jornada de las ligas y a cada acta cerrada. Tras cada copia, `SquadRosterReconciliation` pone también la nota de las
  líneas del acta interna que esperaban al resultado.
- **Lo que pide un usuario.** Un acta que falta se pide a la cola compartida (`SheetDownloads`) y la descarga el entorno
  que tiene el bloqueo; llega con la siguiente copia.
- **Lo que cambia la administración** de los datos reales (ajustes de la pasada, cola de actas, temporada en curso,
  importar un escudo) se hace contra la base real (`IRealData`) y se copia enseguida.
- **Conexión.** `ConnectionStrings:RealData`: en Visual Studio, la de `appsettings.Development.json` o
  `appsettings.FakeDatos.json`; en Docker la arma `Start-Docker.ps1` en el mismo SQL Server que la base del entorno
  (`TT_REAL_DB_CONNECTION`, también en `.env.production`). El login `atilen_app` necesita `db_owner` en ella
  (`scripts/local-sql-login.sql`).
- **Crearla.** Se creó el 03-11-2026 desde la base de desarrollo, que era la más al día, arrancando una vez con
  `--RealData:SeedFromThisEnvironment=true`: si la base real está vacía, se llena con los datos reales de la base del
  entorno (sin lo de los clubes) y con el estado de sus descargas, antes de que la migración del entorno quite esas
  tablas.

## Claves

- `Jwt:Key` (mínimo 32 caracteres) solo está definida en `appsettings.Development.json` y `appsettings.FakeDatos.json`
  (de la API y del servicio de vídeo, que valida los mismos tokens). Para otros entornos usa user-secrets (los dos
  proyectos comparten el mismo almacén, `atilen-api`) o variables de entorno (`TT_JWT_KEY` llega a los dos
  contenedores):

```bash
dotnet user-secrets set "Jwt:Key" "una-clave-larga-y-aleatoria" --project src/Atilen.Api
```

- `ConnectionStrings:Default` (SQL Server) está vacía en `appsettings.json` a propósito: en desarrollo la dan
  `appsettings.Development.json` y `appsettings.FakeDatos.json`; en otros entornos, user-secrets o la variable `ConnectionStrings__Default`
  (p. ej. `Server=mi-servidor;Database=Atilen;User Id=atilen;Password=...;Encrypt=True`). La conexión
  reintenta ante errores transitorios y usa consultas divididas para las colecciones.
- `Jwt:*`: `ExpirationMinutes` (15, el token de acceso de las cuentas), `AdminExpirationMinutes` (720, el del
  administrador, que no renueva), `RefreshDays` (30, «Mantener la sesión iniciada»), `SessionHours` (12, sin marcarlo),
  `RefreshMaxDays` (90, tope de cualquier sesión), `RefreshGraceSeconds` (30, margen del token de renovación anterior)
  y `MaxSessionsPerUser` (10). Las sesiones están en la tabla `AuthSessions` con la huella (SHA-256) del token, nunca
  el token; lo cerrado o caducado hace más de una semana se borra al abrir otra.
- `Passkeys:ServerDomain` (`TT_PASSKEYS_DOMAIN`): el dominio en el que valen las passkeys de «Entrar con huella o cara»
  (el RP ID de WebAuthn), solo el nombre (`atilen.com`, sin `https://` ni puerto; si no, la API no arranca). Vacío, el
  de cada petición: `localhost` o el túnel en desarrollo y datos falsos. En publicación, el de la web, para que valgan
  con y sin `www` aunque la API esté en otro subdominio. Cambiarlo deja sin valor las ya dadas de alta (se entra con la
  contraseña y se añaden otra vez). Nunca una IP: los navegadores no lo admiten.
- `Cors:AllowedOrigins` incluye el frontend de Vite (`http://localhost:5173`); admite credenciales para que la cookie
  de la sesión llegue a `/api/auth` desde otro puerto.
- `Email:*` (el correo: carpeta de pruebas o SMTP) y `DataProtection:KeysDirectory` (las claves que firman el enlace de
  la contraseña nueva): ver [*Correo*](correo.md).
- `Alerts:Email` (`TT_ALERT_EMAIL`): a quién se avisa por correo de un trabajo que falla, un aviso de la pasarela que
  no se aplica o un cobro rechazado (vacío, a nadie; mal escrita, la API no arranca). Ver *Avisos al administrador* en
  [*Trabajos*](trabajos.md).
- `Backup:*` (las copias de seguridad: cada cuánto, las carpetas, qué ficheros, la prueba semanal y el almacén) y
  `ConnectionStrings:Backup` (opcional, un login aparte para copiar y restaurar): ver [*Copias de seguridad*](copias-de-seguridad.md).
  Encendidas en Pilot y Production; mal configuradas la API no arranca, y Production no arranca sin ellas ni fuera de
  R2. La clave de cifrado (`TT_BACKUP_KEY`) y la del bucket (`TT_BACKUP_R2_*`) son secretos del `.env`.
- `WebPush:*`: las claves VAPID y el contacto (secretos: ver [*Notificaciones push*](notificaciones-push.md)), `TimeToLiveHours` (24) y
  `MaxAgeHours` (12). `AllowedHosts` (los servicios push admitidos) está en `PushOptions`: lo que se ponga en la
  configuración se añade a esa lista.
- `Registration:ClubInviteRequired` (true: beta cerrada, un club solo se da de alta con una invitación del
  administrador), `Crests:*` (carpetas de escudos y fotos; `ClubUploadsOnly`), `InjuryDocuments:Directory` (pruebas e
  informes de las lesiones, `data/medical`) y `QualificationDocuments:Directory` (documentos de las titulaciones del
  cuerpo técnico, `data/qualifications`). Las dos últimas carpetas no las sirve nadie: cada fichero sale solo por la API.
- `Licensing:Provider` (`mock` o `stripe`) y `Licensing:Stripe:*`: la clave secreta y la del webhook son secretos
  (user-secrets, o `TT_STRIPE_SECRET_KEY` y `TT_STRIPE_WEBHOOK_SECRET` de `.env.production`); las URL de vuelta las
  pone `compose.yaml` con `TT_PUBLIC_URL`. `Passes:*`: días para canjear, parte del club, moneda y, con sus valores en
  `PassOptions`, el mínimo para cobrar, el cobro automático, la demora de la pasarela de cobros simulada y si se puede
  vender con ella (`SimulatedPayments`, false en Production).
- `OfficialSheets:*` (asturfutbol.es: URL base, ritmo, códigos de sección, minutos reglamentarios), `Videos:*`
  (carpeta de trabajo, tamaño máximo, trozo, formatos, vida de los tickets), `Videos:Storage:R2:*` solo en el servicio
  de vídeo (cuenta, bucket y carpeta del entorno; la clave de R2, user-secrets o
  `TT_R2_ACCESS_KEY_ID`/`TT_R2_SECRET_ACCESS_KEY`, que `compose.yaml` pasa al contenedor de vídeo y a ningún otro) y, en el servicio de vídeo, `VideoProcessing:*` (CRF,
  preset, alto máximo, audio, umbral para dejar tal cual, intentos, rutas de ffmpeg y ffprobe), `Highlights:*` (jugadas
  destacadas: intentos, cada cuánto se mira la cola, calidad del recorte y de la portada y horas que se deja
  un recorte sin dueño) y `Analysis:*` (el
  reparto del análisis: activado, intentos, alquiler, enlace de descarga y huellas de las claves de los trabajadores);
  en el trabajador de análisis, `AnalysisWorker:*` (dirección de la app, clave, ruta de `uv`, carpeta del analizador,
  tramo de prueba): ver cada `appsettings.json`.
