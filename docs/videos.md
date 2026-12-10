# Vídeos de partido

Todo lo del vídeo lo atiende el **servicio de vídeo** (`src/Atilen.Videos`), un segundo proceso web de la
solución con las mismas capas, la misma base de datos y las mismas reglas de acceso que la API, para que subir, servir y
comprimir vídeos de varios GB no cargue a la API. Sus rutas van bajo `/media` y acepta el mismo JWT (misma `Jwt:Key`,
emisor y audiencia; en local, los dos proyectos comparten los user-secrets). En Docker es el contenedor `videos`, con
ffmpeg en la imagen; en Visual Studio se arranca junto a la API (puerto 5081). La API conserva la lista de vídeos de un
partido (`GET /api/matches/{id}/videos`), que lleva el estado de la compresión, y
`GET /api/matches/{id}/videos/progress` da solo el estado y el avance de los que ya se ven (una consulta, hasta 20),
para seguir la compresión sin pedir la lista.

**Subida.** El cuerpo técnico vigente sube el vídeo del partido entero o en dos partes (`VideoPart`: `Full`,
`FirstHalf`, `SecondHalf`; nunca mezcladas y cada parte una sola vez por plantilla); el club no sube ni borra vídeos
(403 `squad.club_read_only`). Solo de un partido ya jugado y solo mp4 o webm (los demás formatos no se reproducen en
el navegador) hasta `Videos:MaxSizeMb` (20 GB). El vídeo se llama como el partido («Local vs Visitante dd-mm-aaaa», con
la parte si va en dos), no como el archivo. La subida va **por
trozos y es reanudable**: `POST /media/squads/{id}/matches/{matchId}/video/uploads` abre una sesión
(`VideoUploadSession`, tabla `VideoUploads`, caduca a las `Videos:UploadExpiryHours` sin recibir trozos), los trozos de
`Videos:ChunkSizeMb` (16 MB, lo que admite el Nginx del frontal) se envían en orden a `PUT
/media/squads/{id}/video-uploads/{uploadId}/chunks/{index}` (cuerpo binario; cada trozo se escribe desde el offset ya
confirmado, así un reintento nunca corrompe el temporal) y `…/complete` publica el vídeo; `GET …/video-uploads/{uploadId}`
dice por dónde va para reanudar y `DELETE …/video-uploads/{uploadId}` cancela la subida y borra el temporal. El
`POST …/video` multipart de una sola vez sigue existiendo para archivos pequeños.

**Espacio de vídeo de cada equipo.** R2 no tiene tope de gasto, así que lo pone la app: abrir una subida (y la subida de
una vez) comprueba que el archivo quepa en el espacio de su equipo (`ClubVideoSpace.EnsureRoomAsync`, 409
`video.club_storage_full` con lo que ocupa y lo que queda; un equipo sin club, `video.club_required`) y la subida
abierta reserva su tamaño hasta completarse, cancelarse o caducar. Cuenta lo que dice la base (`MatchVideo.SizeBytes`,
que baja al comprimir), no el bucket: la app es la única que escribe en él. Dos subidas que se abren a la vez pueden
pasarse un poco del espacio (no hay bloqueo entre ellas); la siguiente ya no cabe. `GET /media/squads/{id}/video-space`
da al cuerpo técnico lo que le queda a su equipo antes de subir; `GET /media/clubs/me/storage` da a la cuenta del club el
resumen, el espacio de cada equipo (con cuántos recortes y lo que ocupan), lo que ocupa cada vídeo, cada recorte que ocupa
espacio (`clips`: equipo, partido, tramo, bytes, cuántas copias del cuerpo técnico, de jugadores y en notas a árbitros, el
título de la primera y si ya se borró el vídeo; de `IHighlightClipStore.GetCountedByTeamsAsync`) y las subidas en curso; y `POST /media/clubs/me/storage/check` lo compara con el
almacén listando solo las carpetas de los archivos del club (`IVideoStorage.ListFolderAsync`, dentro de la carpeta del
entorno), sin devolver claves de archivos. El administrador ve en [*Licencias*](licencias-pases-y-cobros.md#licencias) el espacio y lo ocupado de cada club.

**Dónde se guarda**: siempre en un bucket de **Cloudflare R2** (`IVideoStorage` → `R2VideoStorage`, AWSSDK.S3,
Apache-2.0; sección `Videos:Storage:R2` del servicio de vídeo, el único proceso que toca los archivos; desde el
02-12-2026 no hay almacenamiento en disco). Cada archivo tiene un nombre legible, por club:
`<carpeta del entorno>/clubs/<club>/2026-11-28-ad-lloreda-vs-quintueles-cf-<12 hex>.mp4` (`equipos/<equipo>/…` si el
equipo no tiene club; con `-1a-parte`/`-2a-parte` si va en dos; `VideoKeys` y `VideoObjectNames`). El final aleatorio
evita choques y que se adivine el nombre.

- `R2:AccountId` (en `appsettings.json`: la cuenta es la misma en todos los entornos), `R2:Jurisdiction` (`eu`: bucket
  creado con la jurisdicción de la UE, los datos no salen de ella), `R2:Bucket` y `R2:Prefix` van en
  `appsettings.{Entorno}.json` del servicio de vídeo. La clave de acceso (`R2:AccessKeyId` y `R2:SecretAccessKey`)
  nunca va en el repositorio: user-secrets (para `dotnet run`), o `TT_R2_ACCESS_KEY_ID` y `TT_R2_SECRET_ACCESS_KEY` del
  `.env` del entorno, que `compose.yaml` pasa solo al contenedor de vídeo (la API no la tiene ni la necesita).
  Sin ella, o con el bucket vacío, el servicio de vídeo no arranca (`AddVideoStorageCheck`, solo en ese proceso), y
  `Start-Docker.ps1` lo dice antes de construir nada si el `.env` no la trae.
- **Un bucket de pruebas para tres entornos**: Development, FakeDatos y Pilot usan `atilen-videos-pruebas`, cada
  uno en su carpeta (`R2:Prefix` = `development`, `fakedatos`, `pilot`). Cada entorno solo crea, lee, lista y borra
  dentro de la suya (una clave de fuera da error), así que la revisión del almacén de uno nunca toma por sobrantes los
  vídeos de otro. Production usa su propio bucket, `atilen-videos` (creado con la jurisdicción de la UE), entero para
  ella y sin carpeta (`R2:Prefix` vacío); su token de R2, solo con «Object Read & Write» en ese bucket.
- La subida por trozos es una subida por partes de R2 (cada trozo, una parte: `Videos:ChunkSizeMb` tiene que ser de 5 o
  más), así que el archivo nunca pasa entero por el servidor. Para decidir si comprimirlo, ffprobe y los trozos de
  prueba leen el original por rangos con un enlace firmado de una hora (`ProcessingLinkAsync`, firmado con la dirección
  interna de R2, no la del navegador; si no se puede leer así, se baja entero). Solo si merece la pena, la compresión baja
  el original a la carpeta de trabajo (`processing/` dentro de `Videos:Directory`, en el volumen del entorno: lo único de
  los vídeos que pasa por el disco del servidor, y se vacía al terminar), comprime allí y sube el resultado por partes
  (`R2:PublishPartSizeMb`). Ningún error que se guarda o se registra lleva el enlace (`FfmpegTranscoder.Trim`). El
  navegador ve y descarga el vídeo con un 302 a un enlace firmado del bucket (`R2:LinkMinutes`), y el trabajador de
  análisis lo baja igual (con rangos para reanudar).
- **Reglas de ciclo de vida de cada bucket, en el repositorio**: `infra/r2/<bucket>.lifecycle.json`, el cuerpo tal cual
  de la API de Cloudflare (plazos en segundos: 2 592 000 = 30 días, 604 800 = 7 días). Son toda la configuración de
  ciclo de vida del bucket, porque la API las sustituye enteras. Las aplica
  `.\infra\r2\Set-R2Lifecycle.ps1 -Bucket <bucket>`: enseña las reglas del bucket y las del fichero, pide confirmación,
  las aplica y comprueba que el bucket ha quedado igual (con `-WhatIf` solo las enseña). Necesita un token de la API de
  Cloudflare con «Workers R2 Storage Write» (para `-WhatIf` basta «Read») en `CLOUDFLARE_API_TOKEN`, o lo pide sin
  enseñarlo y no lo guarda. No vale la clave S3 del servicio de vídeo, que sigue pudiendo solo leer y escribir archivos
  (R2 le contesta 403 al pedir las reglas). En `atilen-videos-pruebas` están aplicadas desde el 08-12-2026; antes solo
  tenía la regla por defecto, que abortaba las subidas sin terminar a 1 día.
  - Cada carpeta de entorno (en publicación, el bucket entero) pasa sus archivos a **acceso poco frecuente a los 30
    días**. Cuesta 0,01 $/GB al mes, frente a los 0,0185 $ de Standard desde 2027, a cambio de 0,01 $ por GB leído y de
    cobrar al menos 30 días aunque se borre antes. Compensa mientras cada vídeo se lea entero menos de unas 0,85 veces al
    mes, que es lo normal pasado el primer mes. El primer mes, que es cuando se comprime, se analiza y más se ve, sigue en
    Standard. Leer uno viejo (verlo, recortar una jugada, volver a analizarlo) cuesta céntimos, y para la app no cambia
    nada: misma clave y mismo enlace firmado. Las jugadas van en las mismas carpetas y pasan igual (R2 solo filtra por
    prefijo), pero pesan poco. Al comprimir, el vídeo es un archivo nuevo y vuelve a empezar en Standard.
  - Las subidas por partes sin terminar se abortan a los 7 días (como la regla por defecto de R2). La app ya descarta las
    caducadas (24 h sin trozos, contadas desde el último), y la regla, que cuenta desde el principio de la subida, solo
    recoge lo que se le escape: a 1 día cortaría una subida reanudada al día siguiente.
  - Ninguna regla borra archivos: solo los borra la app. Si no, la base y el espacio de cada club contarían vídeos que ya
    no están.
  `R2LifecycleTests` comprueba que cada entorno del servicio de vídeo tiene su regla en el fichero de su bucket, que no
  sobra la de ningún entorno, que ningún campo está mal escrito (Cloudflare lo ignoraría sin avisar) y lo anterior. No
  hace falta ninguna regla CORS (el reproductor no pide el vídeo con `crossorigin`).

**Compresión.** Un partido entero grabado con un móvil a 1080p pesa unos 6 GB (8 Mbps). Al publicarse, el vídeo queda
`Uploaded` (en cola) y el worker del servicio (`VideoProcessingWorker` → `VideoProcessor` → `FfmpegTranscoder`) lo
recomprime de uno en uno con ffmpeg a **H.264 sin bajar de 1080p** (solo se reduce lo que venga por encima de
`VideoProcessing:MaxHeight`), calidad constante `VideoProcessing:Crf` (22, visualmente igual que el original), preset
`medium`, audio AAC a 128 kbps y `faststart`: entre dos y tres veces menos. Un archivo que ya venga en H.264/MP4 a
1080p o menos y por debajo de `VideoProcessing:SkipBelowKbps` se deja tal cual (`TranscodePlan`). Si se reproduce en el
navegador pero pesa más, **se prueba antes**: se comprimen `VideoProcessing:SampleCount` trozos de `SampleSeconds`
repartidos por el vídeo (3 de 20 s, en el 25, 50 y 75 %) y, si el caudal resultante no ahorra al menos
`MinSavingPercent` (25 %), se deja tal cual («se deja tal cual, comprimirlo solo ahorraría un 6 %» en `/jobs`).
Recomprimir lo que ya viene comprimido (de la cámara, de un editor o de aquí) apenas lo aligera, gasta un par de horas de
CPU y pierde calidad. Los vídeos cortos (menos de tres veces lo que suman los trozos) y los que no se reproducen en el
navegador (otro códec, otro contenedor, más de `MaxHeight`) se comprimen sin probar. Si el comprimido sale igual o más
pesado y el original ya se reproduce en el navegador, se descarta (`DiscardWorkFile`) y se queda el original («se deja
tal cual, comprimido ocupaba más»). Estados (`VideoStatus`):
`Uploaded` → `Processing` (con `progress` en %, leído de `-progress` de ffmpeg y guardado cada pocos segundos; 0
mientras se prepara y 100 mientras se guarda el comprimido, así la página dice en qué fase está y calcula lo que queda)
→ `Ready`, o `Failed` con el motivo (como mucho `VideoProcessing:MaxAttempts` intentos). **En todos los estados
el vídeo se ve y se descarga**: hasta `Ready` se sirve el original; al terminar, tras comprobar con ffprobe que el
comprimido dura lo mismo, se cambia la clave de almacenamiento, se guarda el tamaño original (`OriginalSizeBytes`,
duración y alto) y se borra el archivo subido. Si falla, se conserva el original. Borrar un vídeo que se está comprimiendo
para ffmpeg (`IVideoProcessingSignal`) y descarta lo hecho; la fila lleva un `rowversion`, así que si el compresor y una
petición tocan a la vez el mismo vídeo quien llega tarde se entera (`ConcurrentChangeException`) y no pisa nada. Al
arrancar, lo que quedó `Processing` en la parada anterior vuelve a la cola y se limpia `processing/`. Cada compresión
queda en `JobRuns` como una ejecución del trabajo `video-transcode` («Compresión de vídeos» en `/jobs`, con su resumen:
«CD Vallobín - Real Titánico (partido completo): de 5,9 GB a 2,3 GB (1080p) en 95 min»). Un partido entero a 1080p
tarda alrededor de una hora y media con los dos núcleos del contenedor (`TT_VIDEOS_CPUS`). Sin ffmpeg instalado
(`VideoProcessing:FfmpegPath`), el worker avisa y los vídeos se quedan en cola.

## Análisis del vídeo: la propuesta de acta interna

Cuando un vídeo queda `Ready`, el compresor lo pone en la cola de análisis (`VideoAnalysisQueue`). El servidor no tiene
GPU: analiza el **trabajador de análisis** (`src/Atilen.AnalysisWorker`), un proceso aparte en el equipo con la
GPU que habla con el servicio de vídeo **solo por HTTP(S)** y con su propia clave, en `/media/analyzer`
(`AnalyzerEndpoints` → `VideoAnalysisProcessor`; ver *El trabajador en otro equipo*). Pide un vídeo, lo baja con un
enlace firmado (o, con todo en el mismo equipo, lo lee del volumen de Docker) y lanza, de uno en uno, el analizador
[`Atilen.Analisis`](../src/Atilen.Analisis/README.md) (Python + GPU) como proceso externo, desde su carpeta
(`AnalysisJobRunner` → `UvVideoAnalyzer`):

```
uv run --frozen tt-analisis analizar <vídeo> --salida <carpeta>/<vídeo> --equipos "<nuestro>,<rival>"
       [--plantillas <salida>/plantillas.json] [--campo LxA] --sin-clips --progreso --camara movil --exigir-gpu [--segmento 20:00-25:00]
```

La carpeta de salida es `<Videos:Directory>/analysis` si lee del volumen y `%LOCALAPPDATA%\Atilen\analizador\<Entorno>\analisis`
si baja el vídeo (la copia va a `…\descargas`). El trabajador pide (`POST /media/analyzer/jobs/claim`), avisa de cómo va
(`…/report`, como mucho uno cada 2 s, con el avance, la etapa y las líneas nuevas del registro, sin las rutas de su
equipo, que dirían el usuario de Windows) y devuelve el resultado
(`…/result`) o el fallo (`…/failure`); la respuesta a cada aviso le dice si seguir, pausar o parar.

- **`MatchVideoAnalysis`** (tabla `MatchVideoAnalyses`, uno por vídeo): `Pending` → `Running` (con `Progress`, que el
  trabajador lee de las líneas `##progreso N` del analizador y manda en sus avisos; el servidor lo guarda cada pocos
  segundos) → `Ready`, o `Failed` con el motivo, o `Cancelled` si lo cancela el cuerpo técnico (en cola o a medias: el
  trabajador lo sabe en la respuesta a su siguiente aviso, `Stop`: para sin devolver nada y lo dice con `…/release`, que
  solo cierra su ejecución), o `Paused` si lo para el
  cuerpo técnico (a medias, la respuesta es `Pause` y el analizador espera donde va sin perder lo hecho; en cola, no se
  entrega hasta que se reanude). Guarda
  la carpeta de salida, **quién analizó** (`AnalyzerName` + `AnalyzerVersion`, p. ej. «Ojeador 1.0.0», del bloque
  `analizador` de `analisis.json`; los análisis anteriores, sin nombre, son «Ojeador 0.x»), los modelos con su
  entrenamiento, motor y huella (`Weights`, que la API solo da al administrador), `acta-propuesta.json` tal cual
  (compacto) y la
  **calidad**: fotogramas analizados, % con balón, % con el campo calibrado y % de fotogramas que se pudieron leer del
  archivo (`ReadFramesPct`, `pct_leido` del analizador; por debajo de 35 %, 50 % y 95 % la propuesta va con aviso, y por
  debajo de 50 % leído el análisis falla: el archivo está dañado o cortado). El mejor recorte de cada jugador seguido va a `MatchVideoAnalysisCrops` (JPEG de un par de KB; el
  trabajador los manda con el resultado, hasta 12 MB entre todos), así la API los sirve sin depender de ningún disco.
- **Campo**: las medidas son las del equipo **local** (`Team.Profile.PitchLengthM/WidthM`), que apunta su club en la
  ficha del equipo; sin ellas el analizador calibra con su campo genérico de 120 × 70 m y la propuesta lo dice.
- **Nunca frena la compresión**: es otra cola y otro proceso, en otro equipo. Si no hay `uv`, no existe la carpeta del
  analizador o no hay GPU (`--exigir-gpu`, código de salida 3), el análisis queda `Failed` con un mensaje claro y se
  puede volver a pedir. Al eliminar el vídeo se borran el análisis y los recortes (y el archivo de R2); el
  trabajador recibe `Stop` en su siguiente aviso (la descarga ya no abre), para el analizador y, en su limpieza de cada
  hora (`POST /media/analyzer/videos/gone`), borra su copia del vídeo y su salida.
- **Fallos y reintentos**: un fallo del propio análisis (`VideoAnalysisException`: sin GPU, vídeo ilegible, propuesta
  de una versión que la app no entiende, JSON con NaN, analizador colgado) es definitivo → `Failed`. Uno pasajero (la
  red, el disco, un enlace de descarga caducado) vuelve a la cola con el motivo a la vista mientras queden intentos
  (`Analysis:MaxAttempts`, 2); una descarga cortada sigue donde se quedó (`Range`). Si el analizador termina con error,
  su salida de error entera queda en el registro y en `stderr.txt` de la carpeta de salida. Un analizador que pasa
  `AnalysisWorker:InactivityMinutes` (15) sin escribir nada se da por colgado y se mata con todo su árbol; en Windows,
  además, los procesos hijos (`uv`, `python`) van en un Job Object y mueren con el trabajador aunque se cierre la
  ventana. Un resultado que no se puede entregar (el servidor no contesta) se reintenta hasta una hora; uno que el
  servidor rechaza (no cabe o no lo puede leer) da el análisis por fallido.
- **Por qué falla** (09-12-2026, para depurar el Ojeador): cada fallo lleva su causa (`FailureCause`:
  `NoGpu`, `Setup`, `Download`, `Crashed`, `Hung`, `TimedOut`, `DamagedVideo`, `BadOutput`, `ResultRejected`,
  `Transient`, `WorkerLost`, `VideoDeleted` o `Unknown`; los fallos de antes de la migración `AnalysisFailureDiagnostics`
  quedan en `Unknown`) y el analizador que lo intentó (`AnalyzerName`/`AnalyzerVersion`, que el trabajador lee de
  `tt_analisis/__init__.py`), también los que vuelven a la cola para reintentarse. La salida de error del intento va en
  `AnalyzerFailure.Diagnostics` y se guarda en `MatchVideoAnalysisDiagnostics` (una fila por análisis, la del último
  intento, borrada en cascada con él): en la base y no en R2 porque es pequeña, vive y muere con el análisis y así no
  aparece como sobrante en la revisión del almacén. El trabajador lee de `stderr.txt` el principio (16 KB) y el final
  (224 KB) y cambia sus rutas por `<salida>`, `<analizador>` y `~`; el servicio guarda como mucho 256 K caracteres
  (principio y final, sin partir ningún carácter). El mensaje que lee el cuerpo técnico sigue siendo una línea.
- **Tiempo de cada etapa**: `TimingsJson` guarda lo que tardó cada etapa del intento en curso (como mucho 20, en orden),
  sin las pausas; la primera, `download`, va desde que el trabajador lo toma hasta que el analizador dice su primera
  etapa (bajar el vídeo y arrancar el analizador). Un fallo cierra la etapa en la que estaba (con el trabajador perdido,
  en su último latido), y un intento nuevo o volver a pedirlo empieza de cero.
- **Arrendamiento**: el análisis en marcha guarda quién lo lleva (`WorkerId`, «nombre@equipo:PID»: el nombre de su
  clave y su proceso) y un latido (`HeartbeatAt`), que renueva cada aviso del trabajador (pregunta cada 3 s si sigue;
  el servidor lo apunta como mucho cada 15 s si no trae nada nuevo). Lo que pasa `Analysis:LeaseMinutes` (10) sin
  avisos vuelve a la cola (el intento cuenta: tras el último, `Failed`). El primer latido de un proceso (`fresh`)
  devuelve a la cola, sin esperar, lo que dejara a medias otro proceso de ese trabajador en ese equipo
  (`Start-Analyzer.ps1` no deja dos a la vez). Así nunca se retoma lo que otro trabajador vivo está analizando, y uno
  que vuelve de un corte de red sigue con lo suyo (si lo pide otra vez, se le vuelve a entregar con otro enlace). Al
  parar el trabajador, lo que estaba a medias vuelve a la cola sin contar el intento (`POST …/release`).
- **¿Hay analizador?**: cada trabajador conectado late cada 30 s (`POST /media/analyzer/heartbeat`, que se guarda en
  `VideoAnalyzerHeartbeats`, uno por `WorkerId`; `DELETE` al pararse). `GET …/video-analysis` devuelve
  `analyzerOnline` (alguno en los últimos 2 minutos) y `analyzerSeenAt`, y el acta interna avisa si hay vídeos
  esperando y ningún analizador encendido.
- Cada análisis queda en `JobRuns` como una ejecución de `video-analysis` («Análisis de vídeos» en `/jobs`: «CD Vallobín -
  Real Titánico (partido completo): 27 jugadores seguidos, balón a la vista en el 19,3 % de los fotogramas y campo
  calibrado en el 66,9 %, en 5 min con Ojeador 2.4.0»). La abre el servidor al entregar el vídeo y la cierra con el
  resultado, el fallo o, si se cancela o el trabajador se para a medias, como detenida o interrumpida (el trabajador
  devuelve su `jobRunId`).
- **La API** (`Application/Videos/Analysis`) enseña la propuesta y la vuelca. Si el partido tiene acta oficial (también
  provisional), el servicio de vídeo manda en el trabajo los que jugaron por lado, con dorsal y minutos
  (`VideoAnalysisProcessor.Roster` → `AnalyzerJob.Roster`, que el trabajador escribe en `plantillas.json`, con la parte
  del vídeo y lo que dura cada parte), y el
  analizador lee el dorsal de cada jugador en el vídeo (PARSeq) y deja la propuesta en su versión 2: una línea por
  jugador identificado (identificador `900000 + equipo·1000 + dorsal`, con `dorsal`, `nombreActa` y `confianzaDorsal`)
  y el `lado` del acta de cada equipo. Con eso la API propone el equipo del club (`suggestedOurTeam`) y la ficha de cada
  jugador (`suggestedSquadPlayerId`: la que `SheetMatcher` cruza con la línea del acta de su lado que lleva ese
  dorsal; un dorsal repetido en el acta no propone a nadie); el cuerpo técnico solo corrige. Sin acta, el analizador
  separa dos equipaciones sin saber cuál es la del club: lo dice el cuerpo técnico (`ourTeam`), que además asigna cada
  jugador seguido («tracklet»; un jugador tiene varios, porque se corta al perderlo de vista) a una ficha. `POST …/apply` escribe con
  `MatchSheetWriter`, el mismo camino que `PUT …/sheet` y `PUT …/team-stats`, en nombre de quien lo vuelca:
  posesión, tiros, tiros a puerta, córners, saques de banda y saques de puerta (cada uno, el valor del equipo y el del
  rival) y, por ficha, tiros, tiros a puerta, paradas, recuperaciones, pérdidas y pases, sumando sus tramos y las dos
  partes del partido (la posesión, ponderada por lo analizado). La posesión llega con su **confianza**
  (`possessionConfidence`: alta, media o baja; el analizador la mide solo sobre el tiempo con balón visto o interpolado,
  `possessionBallPct`): con confianza baja se enseña en la propuesta, pero no entra en la media ni se vuelca
  (`VideoProposalTeam.UsablePossessionPct`). Reglas (`VideoSheetMerge`): un cero de la propuesta
  nunca borra lo apuntado; lo que cambiaría un valor del acta exige `overwrite = true` (si no, 409 con la lista «tiros
  de Pelayo (6 → 4)»); los goles solo se apuntan a quien no tenga ninguno; una línea nueva se crea con los minutos que
  se ha visto al jugador. Volver a analizar olvida la propuesta y las asignaciones, nunca el acta.
- **Configuración**. En la API, `Analysis:Enabled` dice si se admiten peticiones de análisis (true en Development y
  FakeDatos; en Pilot y Production, `TT_ANALYSIS_ENABLED` del `.env`). En el servicio de vídeo (`Analysis:*`): `Enabled`
  (el mismo valor; el compresor encola cada vídeo al terminar), `MaxAttempts` (2), `LeaseMinutes` (10),
  `DownloadLinkMinutes` (360: lo que vale el enlace firmado de la descarga) y `Workers`, los trabajadores que pueden
  entrar, cada uno con `Name` y `KeyHash` (la huella SHA-256 de su clave; en Development y FakeDatos, la de la clave de
  pruebas; publicado, `TT_ANALYZER_NAME` y `TT_ANALYZER_KEY_HASH`). En el trabajador (`AnalysisWorker:*`, en
  `src/Atilen.AnalysisWorker/appsettings.{Entorno}.json`): `Server` (la dirección de la app; en local
  `http://127.0.0.1:8180`), `Key` (solo la de pruebas de los entornos locales; la de publicación la pone
  `Start-Analyzer.ps1`), `UvPath` (admite variables de entorno: `%APPDATA%\Python\Python314\Scripts\uv.exe`),
  `Directory` (carpeta del analizador, `../Atilen.Analisis` desde el proyecto), `WorkDirectory` (su carpeta,
  `%LOCALAPPDATA%\Atilen\analizador\<Entorno>`, donde baja los vídeos y deja la salida), `Segment` (solo un
  tramo, para probar:
  `AnalysisWorker__Segment=20:00-25:00`), `Camera`, `RequireGpu`, `PollSeconds` (cada cuánto pide trabajo con la cola
  vacía), `TimeoutMinutes` e `InactivityMinutes`. Una petición sin nadie que la atienda espera en cola, y la app lo dice.
- **En Docker el analizador no corre**: la imagen del servicio de vídeo solo lleva .NET y ffmpeg; comprime, encola y
  reparte (`Analysis:Enabled` y las huellas salen de su `appsettings.{Entorno}.json`), pero no analiza. Quien analiza es
  el trabajador, que arranca **`Start-Analyzer.ps1`** en el equipo con la GPU (`dotnet run --project
  src\Atilen.AnalysisWorker`). En Development y FakeDatos va con la clave de pruebas contra `TT_PUBLIC_URL` del
  `.env` (`http://127.0.0.1:8180`) y, como en cualquier otro equipo, baja cada vídeo por la app (302 al enlace firmado
  de R2): ya no hay carpeta compartida con el volumen de Docker. Además: `-Environment FakeDatos|Development|Pilot|Production`,
  `-Server https://…` y `-Segment 20:00-25:00` para probar; `-Database`, `-Port`, `-Download` y `-VideosDirectory` ya
  no hacen nada. Antes de arrancar comprueba, y dice qué falta: `uv`, `uv sync --frozen` del analizador, que torch vea
  CUDA y los pesos de `modelos/`. Solo uno por entorno a la vez (mutex
  `Local\Atilen.Analizador.<Entorno>`), y su salida queda en `%LOCALAPPDATA%\Atilen\analizador-<entorno>.log`.
  **`Start-Docker.ps1 -Environment FakeDatos|Development` lo lanza solo** en una ventana minimizada si encuentra
  `nvidia-smi` y `uv` y no hay ya uno en marcha (`-NoAnalyzer` para no lanzarlo). El vídeo bajado y la salida se
  quedan en la carpeta del trabajador hasta que el club borra el vídeo.
- **Visor del Ojeador** (`Start-Visor.ps1`, o doble clic en `Visor-Ojeador.cmd`): un programa aparte, en una ventana
  propia de este equipo, para ver encima del vídeo lo que hizo el analizador en cada análisis (jugadores, balón, campo
  y cómo salen las estadísticas). Lee las carpetas de salida de la carpeta del trabajador
  (`%LOCALAPPDATA%\Atilen\analizador\<entorno>\analisis`) y las de prueba del analizador (y, si quedan, las de
  antes del 02-12-2026 en el volumen de Docker, por `\\wsl.localhost`); no toca la app ni la base. Ver el [README del analizador](../src/Atilen.Analisis/README.md#el-visor-del-ojeador-25-11-2026).

### El trabajador en otro equipo

En la beta la app va en un servidor sin GPU y el trabajador se queda en el equipo con la GPU (o, más adelante, en una
GPU en la nube bajo demanda). No necesita nada del servidor salvo su dirección pública: ni la base (SQL Server nunca
se abre a internet), ni su disco, ni otra puerta que el HTTPS de la web, por la que el Nginx del frontal reenvía
`/media` al servicio de vídeo. Para montarlo:

1. En el equipo con la GPU, `.\New-AnalyzerKey.ps1 -Environment Production` (o `Pilot`; `-Name` para otro nombre que
   el del equipo). Crea una clave aleatoria, la guarda cifrada con DPAPI para ese usuario de Windows en
   `%LOCALAPPDATA%\Atilen\analizador-<entorno>.clave` y escribe solo lo que va en el servidor: el nombre del
   trabajador y la huella SHA-256 de la clave, nunca la clave.
2. En el servidor, en `.env.production`: `TT_ANALYSIS_ENABLED=true`, `TT_ANALYZER_NAME` y `TT_ANALYZER_KEY_HASH`, y
   volver a crear los contenedores `api` y `videos` (`compose.production.yaml` los pasa a `Analysis:Enabled` y
   `Analysis:Workers:0`).
3. En el equipo con la GPU, `.\Start-Analyzer.ps1 -Environment Production -Server https://<dirección de la app>`.

Cada llamada lleva `Authorization: Analyzer <clave>` y `X-Analyzer-Instance: <equipo>:<proceso>`
(`AnalyzerAuthenticationHandler`, que compara la huella en tiempo constante). La clave solo abre `/media/analyzer` y la
descarga de los vídeos que ese trabajador tiene asignados, y el token de una cuenta no entra ahí. El enlace de la
descarga lo firma el servidor (HMAC con una subclave de `Jwt:Key`), caduca a los `DownloadLinkMinutes` y solo vale
mientras el análisis sea de quien lo pide. Para cambiar la clave: `New-AnalyzerKey.ps1 -Force` y la huella nueva en el
`.env`; para retirarla, quitar la huella. La clave de pruebas de Development y FakeDatos va en el repositorio, que es
público: solo vale porque esos entornos escuchan únicamente en el loopback del equipo y sus `appsettings` nunca llegan a
Pilot ni a Production (un test lo comprueba). No abras FakeDatos ni Development por un túnel. El Nginx limita cada petición a 20 MB: el resultado lleva solo la propuesta y
los recortes (hasta 12 MB), nunca el vídeo. Si se corta la red, el trabajador reintenta con esperas crecientes y
respeta los `429` del límite de llamadas (`Retry-After`); lo que tenía a medias sigue siendo suyo mientras no pase el
alquiler. Las rutas, con ejemplos, en `Atilen.Api.http` (*Trabajador de análisis*).

**Acceso** (`VideoAccess`): un vídeo nunca es público. Lo ven la plantilla que lo subió (club, cuerpo técnico vigente y
jugadores vinculados: `Owner`), el administrador (`Admin`) y quien tenga un pase del partido que lo incluya (`Pass`);
de una plantilla pública se puede pedir el acceso al club (`Locked`). Descargan el archivo el club, el cuerpo técnico y
los pases con descarga. Lo borra solo el cuerpo técnico vigente (`DELETE /media/videos/{id}`): el club consulta la
plantilla pero no la lleva, así que la lista no le ofrece «Eliminar» (`CanDelete`) y el borrado le responde 403
`squad.club_read_only`. Como el reproductor no puede enviar el JWT, `POST /media/videos/{id}/ticket` emite un ticket
de vida deslizante (`Videos:TicketMinutes`, tope `Videos:TicketMaxHours`, en memoria del servicio) y
`GET /media/videos/{id}/stream?ticket=` sirve el archivo con soporte de rangos (206); la descarga tiene su propio ticket
(`…/download-ticket` y `…/download?ticket=`). Con los vídeos en R2 las dos rutas comprueban el ticket igual y responden
302 a un enlace firmado de R2 (`R2:LinkMinutes`, 240: cubre un partido con pausas; el de descarga, con el nombre del
partido), y el navegador pide allí los rangos: el vídeo no pasa por el servidor. Por eso la CSP del frontal deja
`media-src https://*.r2.cloudflarestorage.com`. Todas las rutas pasan por la puerta de licencias del equipo que subió el
vídeo. La retransmisión en directo queda para más adelante.

**Vídeos en la administración** (`/jobs` → «Vídeos», 02-12-2026). Rutas del servicio de vídeo, no de la API (el almacén
y sus claves solo los tiene él), con la política del administrador:

| Método | Ruta | Para qué |
|---|---|---|
| GET | `/media/admin/videos` | Todos los vídeos publicados con club, equipo, quién lo subió, estado, lo que ocupa y ocupaba, personas que lo han visto, estado del análisis (con la causa de su último fallo y el analizador) y clave del archivo; totales, subidas sin cerrar, espacio libre (null en R2) y dónde se guardan |
| GET | `/media/admin/videos/{id}/analysis` | El análisis del vídeo por dentro: estado, intentos, analizador, causa y motivo del fallo, trabajador, tiempo de cada etapa (la que está en curso, marcada) y la salida de error del último intento fallido (solo si es de la petición vigente). 404 si el vídeo no tiene análisis |
| POST | `/media/admin/videos/{id}/ticket` | Ticket de reproducción para el administrador (sin pase ni descarga; no cuenta como visualización). Va aquí porque con su token las rutas de las cuentas solo admiten lecturas |
| GET | `/media/admin/videos/storage` | Revisión del almacén: recorre la carpeta o el bucket (sin `uploads/`, `processing/` ni `analysis/`) y lo cruza con la base: archivos sobrantes (sin vídeo ni subida que los use; `canDelete` si llevan más de 24 h) y vídeos cuyo archivo falta |
| POST | `/media/admin/videos/storage/orphans/delete` | Borrar hasta 500 sobrantes; cada clave se vuelve a comprobar en el momento y lo que ya no cumple vuelve en `skipped` |

**Visualizaciones** (`MatchVideoView`, tabla `MatchVideoViews`, 01-12-2026): una fila por persona y vídeo (índice único
`VideoId` + `UserId`, con el perfil de jugador, técnico o club que lo vio, la primera y la última vez, cuántas veces y si
lo vio con un pase). El contador de la lista de vídeos (`MatchVideoDto.Views`) son **personas distintas**, y lo ve todo
el que puede ver el vídeo (`null` para los demás). La reproducción la apunta el servicio de vídeo con
`POST /media/videos/{id}/views` (cuerpo `{ "ticket": "…" }`): el ticket tiene que ser de reproducción, de ese vídeo y de
quien llama, y con al menos `Videos:ViewMinSeconds` (5 s) desde que se dio; si no, 403 o 422. El acceso se vuelve a
mirar en ese momento (un pase revocado ya no cuenta). El frontal la manda cuando el reproductor lleva 10 s de vídeo
avanzando reproduciéndose (los saltos no cuentan), así que abrirlo no es verlo. Volver a verlo dentro de
`Videos:ViewRepeatMinutes` (30) desde la última vez solo mueve la última vez; pasado ese margen, suma una en «veces».
**No cuentan** quien lo subió ni el club del equipo, ni el administrador. Quién lo ha visto
(`GET /media/videos/{id}/views`, `MatchVideoDto.CanSeeViewers`) solo lo ven la cuenta que lo subió, mientras siga en el
cuerpo técnico, y el club del equipo; al resto, 403 `video.viewers_owner_only` (y nunca ids ni correos: nombre, tipo de
cuenta, con pase o no, primera y última vez y veces). Las visualizaciones se borran con el vídeo (y en cascada con su
perfil); dos primeras reproducciones a la vez de la misma persona chocan con el índice único (409) y cuentan una.

**Jugadas destacadas** (`Application/Highlights`, rutas en `Atilen.Videos/Endpoints/HighlightEndpoints.cs`,
06-12-2026). Las guardan el cuerpo técnico vigente y los jugadores vinculados de la plantilla dueña del vídeo, con la
licencia que cubre el vídeo (`RequireLicense(LicenseScope.Video)`); a cualquier otro, 403 `highlight.not_allowed`.
`GET /media/videos/{id}/highlight-editor` dice si puede (`canCreate`), si elige protagonistas (solo el cuerpo técnico),
los límites del tramo y su cupo (`quota`), con los jugadores en activo de la plantilla.
`POST /media/videos/{id}/highlights` (inicio, final, título, tipo, origen `Manual` u `Ojeador`, protagonistas y
`sendToPlayers`) reutiliza el recorte de ese tramo si ya existe; si el club lo cubre y para el club es nuevo, tiene que
caber en su espacio (`ClubVideoSpaceGuard`, con lo que ocupa el recorte o, si aún no está, lo que ocupará según lo que
ocupa el vídeo por segundo). El mismo tramo dos veces en una biblioteca es 409 `highlight.already_saved`.

- **Cupo** (decidido por Diego el 06-12-2026; `HighlightAllowances`, el único cálculo, que usan el editor, guardar,
  mandar y `GET /media/highlights/quota`): al cuerpo técnico el club de la plantilla le cubre todas hasta
  `HighlightsPerAccount` (200). A cada jugador su club le cubre `HighlightsPerPlayer` (10) **a la vez**; con su licencia
  individual en vigor (prueba o pagada) guarda más hasta `HighlightsPerAccount`, y esas no las cubre el club
  (`CoveredByClubId` null, no ocupan su espacio). Lleno de las del club y sin licencia, 409 `highlight.club_quota_full`;
  en el máximo por cuenta, `highlight.limit_reached`. Sin club con licencia vigente, el jugador solo guarda con la suya.
  El recuento (`HighlightStore.CountAsync`) decide en C# si hay club que cubra: sin él, las cubiertas son 0 sin
  preguntar a SQL Server (con el club nulo dentro de la consulta, EF la reducía a `COUNT(NULL)`, que SQL Server rechaza,
  y el cupo del cuerpo técnico o de un jugador sin club daba un 500). Lo cubre `HighlightStoreSqlTests`.
- **Al dejar el club** (`HighlightCoverRelease`, desde `RemoveSquadPlayerCommand` y `LeaveSquadAsPlayerCommand`): si
  no sigue en otro equipo del mismo club (un filial no cuenta como irse), sus jugadas cubiertas pasan a su cuenta
  (`ReleaseClubCover`), dejan de ocupar el espacio de su equipo y le llega el aviso `HighlightCoverEnded` («Tus jugadas
  pasan a tu cuenta», a `/mis-jugadas`) con su push. Las conserva y las ve; para guardar otras necesita su licencia o
  un club nuevo, que le cubre otras tantas.
- **El club**: `GET /media/clubs/me/highlights` da, por equipo, cada jugador vinculado con las que le cubre ahora y sus
  jugadas de los vídeos del club (también las de su licencia), y aparte los que ya se fueron (`former`). Puede verlas
  (ticket y portada) pero no cambiarlas ni quitarlas.

- **Clubes cerrados**: un año después de que un club se dé de baja, `ClosedSquadVideosWorker` (en el servicio de vídeo,
  al arrancar y cada 6 horas) elimina los vídeos de sus plantillas como si los eliminara el club y descarta sus subidas
  a medias (`DeleteClosedSquadVideosCommand`); la API borra después la plantilla entera. Ver
  [*Datos personales*](datos-personales.md#plazos-de-conservación).

- **Recorte**: `HighlightRenderWorker`, en el servicio de vídeo y aparte de la compresión (una jugada no espera detrás
  de un partido), se despierta al guardar una (`IHighlightRenderSignal`) o cada `Highlights:PollSeconds` (30), toma el
  siguiente recorte pendiente y `HighlightRenderer` lo corta con ffmpeg (`FfmpegTranscoder` como `IVideoClipper`): `-ss`
  antes de `-i` sobre el enlace firmado de R2, así que no baja el partido, y recodificando (`Crf` 20, `Preset`
  veryfast, hasta `MaxHeight` 1080, AAC a `AudioKbps`) para cortar en el fotograma exacto. El MP4 va a
  `clubs/<club>/jugadas/` y la portada (JPEG de `PosterHeight`, 360 px) a la base. Un fallo se reintenta hasta
  `MaxAttempts` (3); al arrancar vuelven a la cola los que se cortaron a medias, y cada hora se borran archivo y fila
  de los recortes que no tiene ninguna cuenta ni ninguna nota a un árbitro desde hace `UnusedHours` (24). El mismo
  trabajo corta las jugadas adjuntas a las notas a los árbitros (ver *Árbitros: jugadas adjuntas*).
- **Mandar**: `POST /media/highlights/{id}/send`, solo el cuerpo técnico vigente y de una jugada suya. Cada jugador
  elegido en activo, con cuenta, que no la tenga y con sitio recibe su copia (origen `Sent`, el mismo recorte: no ocupa
  más; la cubre su club si le quedan plazas o su licencia), el aviso `HighlightReceived` (a `/mis-jugadas`) y su
  notificación push. `GET …/recipients` da la plantilla con `hasAccount`, `alreadyHas`, `protagonist` y `hasRoom`. Una
  jugada cuyo recorte falló no se manda (409 `highlight.not_sendable`).
- **Ver**: ticket como el de los vídeos (`POST …/ticket`) y `GET …/stream?ticket=`, que responde 302 al enlace firmado
  (`Cache-Control: no-store`); la portada, `GET …/poster` con la sesión. Puede la dueña y, en las de un jugador, la
  cuenta del club del vídeo (`HighlightOwners.ViewableAsync`). Desde su espacio de vídeo, la cuenta del club ve además
  cualquier recorte de sus equipos, también los del cuerpo técnico y los de las notas a árbitros, por el recorte y no por
  la jugada (`/media/clubs/me/storage/clips/{clipId}/ticket`, `…/stream?ticket=` y `…/poster`, en `ClubClipViewing.cs`):
  el recorte de otro club no existe para ella (404) y el ticket solo vale para ese recorte y para verlo, no para descargarlo.
- **De quién son**: de la cuenta. Siguen aunque deje la plantilla o el club y aunque se borre el vídeo; se borran con su
  perfil. Cada una es un MP4 aparte con solo su tramo (ver *Recorte*): se ve sin cargar el partido y ocupa lo suyo. El
  club ve en `/media/clubs/me/storage` cuántos recortes cubre y lo que ocupan
  (`highlights`, `highlightBytes` y, por equipo, `highlights` y `highlightBytes`) y cada uno en `clips`, y la revisión del
  almacén de la administración cuenta sus claves como conocidas.
