# Docker

La API, el servicio de vídeo y el frontal se levantan en contenedores con sus imágenes, unidos por la red
`atilen-net`: el Nginx del frontal ([Atilen-Front](https://github.com/diegoesp10/Atilen-Front))
reenvía `/api` al contenedor `api` y `/media` al contenedor `videos`, así que la web, la API y el servicio de vídeo
comparten origen. Con Docker Desktop en modo Linux:

```powershell
.\Start-Docker.ps1                                   # desarrollo: API en Development (base según TT_DEV_DATABASE)
.\Start-Docker.ps1 -Database Local                    # desarrollo con el SQL Server de Windows (la base de Visual Studio)
.\Start-Docker.ps1 -Database Container                # desarrollo con un SQL Server propio en un contenedor
.\Start-Docker.ps1 -Database Local -WithJobs          # desarrollo con la base de Visual Studio y los trabajos por horario
.\Start-Docker.ps1 -Environment FakeDatos            # datos falsos: base atilen_DatosFake (clubes inventados)
.\Start-Docker.ps1 -Environment Production           # publicación: secretos de .env.production
.\Start-Docker.ps1 -Environment Production -WithDatabase   # publicación con el SQL Server en este equipo
.\Start-Docker.ps1 -Environment Pilot                # piloto con clubes: publicación con la base atilen_Piloto
.\Start-Docker.ps1 -SkipBuild                         # reutiliza las imágenes
.\Start-Docker.ps1 -ReplaceData                       # vuelve a copiar escudos y fotos de src/Atilen.Api/data
.\Start-Docker.ps1 -Environment FakeDatos -NoAnalyzer # sin lanzar el analizador de vídeo (Start-Analyzer.ps1)
.\Start-Docker.ps1 -UpdateMinutes 5                   # lo que avisa la web que tarda el cambio (2 por defecto)
```

**Aviso «Actualizando» de la web**: mientras se cambian los contenedores de la API y del servicio de vídeo, quien tenga
la web abierta ve su página «Actualizando» (cuánto falta, y al acabar vuelve sola a donde estaba) y no la de error. El
script lo enciende antes de `compose up` y lo apaga al acabar, salga bien o mal, con el `atilen-status` del contenedor
de la web (`docker exec atilen-web atilen-status updating <minutos>` / `live`; ver [«Docker»](https://github.com/diegoesp10/Atilen-Front/blob/HEAD/docs/docker.md) en el frontal).
Sin la web en marcha no hace nada. Para publicar a mano en el servidor, lo mismo antes y después del cambio.

En Development y FakeDatos, si el equipo tiene GPU de NVIDIA (`nvidia-smi`) y `uv`, el script lanza al final
`Start-Analyzer.ps1` en una ventana minimizada (si no hay ya uno de ese entorno en marcha) para que los vídeos se
analicen sin más pasos. En Pilot y Production no: el trabajador va en el equipo con la GPU, con su propia clave (ver
[*El trabajador en otro equipo*](videos.md#el-trabajador-en-otro-equipo)).

El script construye las dos imágenes una detrás de otra, primero la API y después el servicio de vídeo. A la vez, los
dos `dotnet publish` y los contenedores en marcha agotan la memoria de la máquina de WSL de Docker Desktop (6 GB en
`.wslconfig`): el 10-12-2026 el montaje se quedó colgado con el motor sin responder.

Desde el repositorio del frontal, su `Start-Docker.ps1` arranca también la API (mismo entorno) si no está en marcha.

**Docker Desktop cerrado o caído**: si Docker no responde, los dos `Start-Docker.ps1` lo abren con
`scripts/Start-DockerDesktop.ps1`. Claude y Codex son apps empaquetadas: lo que lanzan ve `%LOCALAPPDATA%` a través de
su capa virtual (`%LOCALAPPDATA%\Packages\<app>\LocalCache\Local`), y Docker abierto desde ahí guarda su socket
`engine.sock` en esa capa. El filtro de la capa no deja abrir un socket AF_UNIX viejo (error 1920): tras un cierre sin
su parada (apagar Windows con Docker abierto, un cierre forzado), con una carpeta `docker-secrets-engine` con socket en
la capa y otra en la real, Docker aparta una, choca con la otra y se cae al arrancar con «initializing Secrets Engine …
El sistema no tiene acceso al archivo». Fuera de la capa el socket se abre y Docker lo aparta solo. El script:

- si el motor ya responde, no hace nada; si Docker está abierto pero caído por ese error, lo cierra (cualquier otra
  caída la deja como está y la cuenta);
- abre Docker con `explorer.exe`, que lo deja fuera de la capa aunque lo pida un agente, y espera al motor;
- si él mismo corre fuera de la capa, antes aparta a `docker-secrets-engine.stale-AAAAMMDD-HHmmss` las carpetas
  `docker-secrets-engine` que tengan algo: la de Docker y las que dejaron las apps en su capa (dentro de la capa,
  apartarlas es justo lo que falla).

Nunca «Reset to factory defaults»: borra imágenes y volúmenes. `.\scripts\Start-DockerDesktop.ps1 -Install` deja en el
menú Inicio «Abrir Docker Desktop (Atilen)», que abre el script del repositorio; `-Uninstall` lo quita. Lo que hace
queda en `%TEMP%\Atilen\docker-desktop.log`, fuera de las capas.

| | Desarrollo (`compose.development.yaml`) | Publicación (`compose.production.yaml`) |
|---|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Development` (`appsettings.Development.json`): `/docs`, errores detallados, clave JWT de desarrollo | `Production` (`appsettings.Production.json`): sin `/docs` (salvo `OpenApi:Enabled` con Basic Auth) |
| Base de datos | `-Database Local`: el SQL Server de Windows del equipo por `host.docker.internal,1433` con el login de `scripts/local-sql-login.sql` (misma base que Visual Studio, sin SQL en Docker). `-Database Container`: SQL Server 2022 Developer en `atilen-db`, volumen `atilen-dev-sql`, desde SSMS en `127.0.0.1,14333` (usuario `sa`) | Externa (`TT_DB_CONNECTION`) o, con `-WithDatabase`, SQL Server Express en `atilen-db` sin puertos publicados (volumen `atilen-sql`) |
| Secretos | `.env.development`, que genera el script la primera vez (contraseña de `sa` aleatoria); la de `/jobs` sale de los user-secrets | `.env.production` (copia de `.env.example`): cadena de conexión, `TT_JWT_KEY`, `TT_ADMIN_PASSWORD`, `TT_PUBLIC_URL`, claves de Stripe, usuario y contraseña del SMTP (`TT_SMTP_USER`, `TT_SMTP_PASSWORD`) |
| Ficheros (escudos, fotos, vídeos) | Volumen `atilen-dev-data` | Volumen `atilen-data` |
| Claves de Data Protection (solo la API) | Volumen `atilen-dev-keys` | Volumen `atilen-keys` |
| Correos | No salen: cada uno queda como `.eml` en `mail/` del volumen de datos (el script dice al acabar dónde) | Por SMTP ([*Correo*](correo.md)) |

**Piloto** (`-Environment Pilot`, `compose.pilot.yaml` encima de `compose.production.yaml`): la API en `Pilot`
(`appsettings.Pilot.json`), lo mismo que publicación (`/jobs` con Microsoft Authenticator, sin `/docs`, todos los
trabajos por horario) para que unos clubes lo
prueben desde este equipo abriendo la web con un túnel (`cloudflared tunnel --url http://127.0.0.1:8180`). Usa su
propia base, `atilen_Piloto`, en el SQL Server de Windows con el login `atilen_app` (la contraseña se toma
de `.env.development`), y su volumen `atilen-pilot-data`. `.env.pilot` se genera la primera vez (clave JWT
aleatoria; `TT_PUBLIC_URL` es la del túnel cuando sea fija) y la contraseña de `/jobs` sale de los user-secrets. Como
todas las visitas llegan por el túnel y Nginx, la IP del visitante se lee dos saltos atrás en `X-Forwarded-For`
(`ReverseProxy:ForwardLimit: 2`), y la que pudiera inventar el cliente más a la izquierda no cuenta. La base se creó como copia de la de desarrollo (`BACKUP ... WITH COPY_ONLY` y
`RESTORE ... WITH MOVE`); sus contadores de peticiones a asturfutbol.es son aparte, así que mientras corre el piloto no
conviene que la API de Visual Studio lance también los scrapeos de actas.

- Para usar el SQL Server local, la API del contenedor (Linux) no puede entrar con la autenticación de Windows: en el
  servidor hay que activar la autenticación mixta y TCP/IP (puerto 1433) y crear el login con
  `scripts/local-sql-login.sql`; su contraseña va en `TT_LOCAL_SQL_PASSWORD` de `.env.development` y
  `TT_DEV_DATABASE=Local` lo deja por defecto. Las dos API (Visual Studio y Docker) pueden compartir la base: el
  historial de trabajos y los contadores de peticiones a las webs están en SQL. Aun así, con `-Database Local` la API
  del contenedor no lanza scrapeos por horario (se lanzan a mano desde su `/jobs`), para no duplicar los de Visual
  Studio: el script añade `compose.nojobs.yaml`, que pone a 0 la sincronización de las ligas (y con ella los árbitros,
  las plazas, los campos y las crónicas) y los barridos de actas (y con ellos las del fin de semana y las sanciones del
  comité). `-WithJobs` los activa.
- Memoria acotada: API 512 MB, servicio de vídeo 2 GB y dos núcleos para ffmpeg (`TT_VIDEOS_MEMORY`,
  `TT_VIDEOS_CPUS`), SQL Server del contenedor 1 GB de uso interno (1,5 GB de contenedor) y web 64 MB
  (`TT_API_MEMORY`, `TT_SQL_MEMORY_MB`, `TT_SQL_CONTAINER_MEMORY`).
- La API y el servicio de vídeo escuchan en el 8080 de su contenedor y solo se publican en el loopback
  (`127.0.0.1:8181` y `127.0.0.1:8182`); los visitantes entran por la web (`127.0.0.1:8180`). `GET /api/health` y
  `GET /media/health` comprueban cada proceso y su conexión con SQL Server (lo usa Docker). El contenedor `videos`
  (`Dockerfile.videos`, Alpine con ffmpeg) arranca cuando la API ya está sana, porque las migraciones las aplica ella, y
  comparte su volumen de datos.
- En el contenedor `ReverseProxy:Enabled = true`: la API lee la IP y el esquema del visitante de `X-Forwarded-*` y no
  redirige a HTTPS (el TLS lo pone quien publique la web, p. ej. un túnel de Cloudflare como en el portfolio).
- La imagen es Alpine con ICU y `tzdata` (cultura `es-ES`, hora de `Europe/Madrid`), usuario sin privilegios y sistema
  de ficheros de solo lectura salvo `/app/data`, `/app/keys` (claves de Data Protection, en un volumen solo de la API)
  y `/tmp`. Las migraciones se aplican al arrancar.
- Las claves de las notificaciones push (VAPID) las genera el script la primera vez en el `.env` del entorno, si
  faltan (publicación las trae en `.env.production`), y `compose.yaml` las pasa a la API con `TT_PUBLIC_URL` como
  contacto: ver [*Notificaciones push*](notificaciones-push.md).
- Copias de seguridad: en piloto y publicación (y con `TT_BACKUP_ENABLED=true` en desarrollo con `-Database Local` y
  datos falsos) el script añade `compose.backups.yaml`, que monta en `/backups` de la API la carpeta de las copias del
  equipo (`C:\AtilenCopias\<Entorno>`, o `TT_BACKUP_DIRECTORY`), le da permiso a la cuenta del SQL Server de Windows,
  genera la clave de cifrado la primera vez (publicación la trae en `.env.production`, como el token del bucket de
  las copias, sin el que no arranca) y elige R2 o la carpeta según haya token. Con `-WithDatabase`, el SQL Server del
  contenedor ve esa carpeta en `/var/opt/mssql/backup`. Ver [*Copias de seguridad*](copias-de-seguridad.md).
- La primera vez, el script copia al volumen los escudos y fotos de `src/Atilen.Api/data` (nunca entran en la
  imagen). La base de desarrollo empieza vacía: la sincronización con futbolasturiano.es la llena sola al arrancar.

**En la CI**: el flujo *Tests* (`.github/workflows/tests.yml`) construye en cada push, en paralelo con los tests, las
dos imágenes (`Dockerfile` y `Dockerfile.videos`, solo amd64) sin publicarlas. La solución compila con todo el
repositorio delante y la imagen solo con lo que copia su Dockerfile, así que un fichero de la raíz que falte en su
`COPY` (como `.editorconfig`, el 10-12-2026) rompe allí la CI y no el despliegue. El analizador no se construye. Si el
servidor resulta ser arm64, conviene que el SDK corra en la arquitectura de quien construye
(`FROM --platform=$BUILDPLATFORM` y `dotnet publish -a $TARGETARCH`), como el build de Node del frontal: si no, la
imagen de arm64 emula .NET entero.

```powershell
docker compose -f compose.yaml -f compose.development.yaml --env-file .env.development ps
docker compose -f compose.yaml -f compose.development.yaml --env-file .env.development logs -f api videos
docker compose -f compose.yaml -f compose.development.yaml --env-file .env.development down   # conserva los volúmenes
docker build --target test .                                                                # tests dentro de la build
docker build -f Dockerfile.videos --target test .                                           # la compresión real con ffmpeg
```
