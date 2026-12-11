# Trabajos en segundo plano y página /jobs

Todo lo que se hace solo son trabajos (la lista, en `Infrastructure/Jobs/JobCatalog.cs`; cuándo toca cada uno, en
`JobScheduler.cs`):

| Trabajo | Cada | Qué hace |
|---|---|---|
| `football-data` | `FootballData:SyncIntervalMinutes` (60 min) | Datos de las ligas (ver [*Ligas, grupos y proveedor de datos*](datos-de-futbol.md)) |
| `official-sheets` | `OfficialSheets:BackgroundScanMinutes` (60 min) | Actas públicas que faltan o toca refrescar, hasta `BackgroundBatch` (60) por pasada |
| `weekly-sheets` | Semanal (`WeeklyQueueDay` y `WeeklyQueueAt`: lunes a las 07:00, hora de la federación) | Pone en cola las actas de los últimos `WeeklyQueueDays` (7) días de las ligas de la federación asturiana |
| `match-officials` | Como `football-data`, nunca menos de 60 min | Equipo arbitral y cuerpo técnico de cada partido con sus tarjetas: de las actas ya descargadas y, si falta, de la página del partido en futbolasturiano.es (hasta 60 por pasada) |
| `league-zones` | 1 día | Puestos de ascenso, promoción y descenso de cada liga (los colores de la clasificación de futbolasturiano.es) |
| `grounds` | 1 día | Campos nuevos al catálogo y su dirección en OpenStreetMap: de una en una y como mucho 4 búsquedas por minuto, como pide la política de uso de su servidor público para un trabajo que se repite (`GroundOptions.Delay`: 15 s como poco entre búsquedas, aunque `Grounds:DelayMilliseconds` diga menos; con un Nominatim propio manda esa clave). Lo encontrado se guarda y no se vuelve a buscar |
| `committee-sanctions` | 3 horas | Sanciones del comité de competición en asturfutbol.es: una petición por grupo, solo si tiene una jornada jugada sin publicar (o una vez por semana) |
| `match-reports` | 1 hora | Crónicas de futbolasturiano.es de los partidos con el acta cerrada, para encontrar lesionados; solo se guardan esas frases |
| `suspension-alerts`, `injury-proposals`, `callup-reminders`, `injury-carry-over` | 1 hora | Avisos de sanciones, posibles lesiones, convocatoria sin enviar el día antes y lesiones abiertas a la temporada nueva; solo leen la base del entorno |
| `official-sheet-alerts` | 1 hora y en cuanto `real-data` trae actas oficiales | Aviso al club y al cuerpo técnico de los dos equipos de cada partido cuya acta oficial se ha cerrado en los últimos 3 días, con lo que dice el comparador frente a su acta interna; una vez por partido y equipo; solo lee la base del entorno |
| `match-reschedules` | 30 min | Pone al día los cambios de horario abiertos con el calendario de la liga (aplicados o sin aplicar; ver [*Cambios de horario*](cambios-de-horario.md)) |
| `preview-accuracy` | 6 horas, al arrancar y en cuanto `real-data` trae resultados | Aciertos de la previa de cada partido jugado, guardados partido a partido en la base del entorno (ver *Aciertos de la previa*) |
| `license-alerts` | 6 horas | Aviso al club cuando su licencia va a acabar sin renovarse y cuando los vídeos de un equipo pasan del 80 % o del 95 % de su espacio |
| `license-renewals` | 1 día | Solo con la pasarela simulada: cobra (sin cobro real) las renovaciones que tocan |
| `data-retention` | 1 día | Plazos de conservación: cumple las bajas de cuenta que han llegado a sus 30 días; borra las plantillas de los clubes cerrados hace un año (cuando el servicio de vídeo ha quitado ya sus vídeos, cada 6 horas) con su taquilla y sus nombramientos, el registro de actividad que ya pasó su plazo (2 años; lo de las bajas, 5), lo que acredita cada baja (5 años), las elecciones de cookies (2), las compras, licencias y cobros de cuentas borradas y clubes cerrados (6) y las solicitudes de piloto (1). Ver [*Datos personales*](datos-personales.md) |
| `pass-payouts` | 5 min | Cobros de los clubes (ver [*Licencias, pases y cobros*](licencias-pases-y-cobros.md)) |
| `real-data` | `RealData:CopyMinutes` (5 min) | Trae a la base del entorno lo nuevo de la base de datos reales |
| `backup` | `Backup:IntervalHours` (6 h; a la hora si falla) | Copia de seguridad cifrada de las bases y los ficheros, en R2 o en otra carpeta; solo con `Backup:Enabled` (piloto y publicación). Ver [*Copias de seguridad*](copias-de-seguridad.md) |
| `backup-restore-test` | Semanal (`Backup:RestoreTest`: domingos a las 5:00, hora de España) | Restaura la última copia en una base aparte, la comprueba y lo borra todo; si falla, avisa por correo (como todos los trabajos) |
| `video-transcode`, `video-analysis` | Externos | La compresión la ejecuta el servicio de vídeo y el análisis el trabajador de análisis desde el equipo con la GPU (el servicio abre y cierra su ejecución): una por vídeo comprimido o analizado; aquí solo se enseña su historial (sin horario ni lanzamiento a mano) |

Los que descargan de webs (`football-data`, `official-sheets`, `weekly-sheets`, `match-officials`, `league-zones`,
`grounds`, `committee-sanctions` y `match-reports`) escriben en la base de datos reales y solo los ejecuta el entorno
que tiene su bloqueo (ver [*Datos reales compartidos*](configuracion.md#datos-reales-compartidos)); su historial vive en esa base. Cada ejecución queda en la tabla
`JobRuns` (automática o a mano, estado, resumen, errores y llamadas hechas) y cada llamada real a una web externa en
`ScrapeRequests` (proveedor, URL, código, duración y ejecución). Al arrancar se lee la última ejecución de cada trabajo
y se espera a que pase su intervalo, salvo los que dependen del código (`RunAtStartup`: `preview-accuracy`, que rehace
lo guardado si cambia la fórmula de la previa), que corren poco después de cada arranque; las que quedaron a medias se
marcan como interrumpidas. Un trabajo puede pedir otro (`JobScheduler.Chain`): si está en marcha, se repite al acabar,
y queda en el historial como automático (lo lanzado desde /jobs, como a mano). Se guardan 30 días de
llamadas y 180 de ejecuciones. Los errores de una ejecución se marcan como vistos o solucionados (dejan de salir en
ámbar) y una ejecución terminada se puede borrar del historial.

**Avisos al administrador.** Si un trabajo falla o termina con errores, el planificador manda un correo a
`Alerts:Email` (`TT_ALERT_EMAIL`; vacío, solo queda en /jobs) con los errores y el enlace a /jobs; una pausa por la
federación o una parada no son fallos. El primero sale en el momento y, mientras siga pasando, uno al día por trabajo
como mucho; la siguiente ejecución correcta lo rearma. Lo mismo para un aviso de la pasarela de pago que agota sus
reintentos (por evento) y un cobro rechazado (por factura e intento; ver
[*Licencias, pases y cobros*](licencias-pases-y-cobros.md)). Cuándo se avisó de cada cosa queda en la tabla
`AdminAlertStates` de la base del entorno (también dentro de una descarga de datos reales), para que un reinicio no lo
repita. Los textos están en `Application/Admin/Alerts` (`AdminAlertCatalog`, `AdminAlertEmails`) y sus muestras, en la
pestaña *Correo* de /jobs. Los trabajos del servicio de vídeo (compresión y análisis) no mandan correo: ese proceso no
tiene la cola de correo; sus fallos se ven en /jobs y en el aviso del vídeo.

La página oculta `/jobs` del frontal (sin enlace en el menú) muestra todo eso y permite lanzar cada trabajo a mano.
Lanzar un trabajo abre «Descargas en directo» (`GET /api/admin/live-downloads`) en su apartado: ahí están todos los
trabajos con su paso en curso y lo último que han tocado (`IJobProgress`, en memoria; el planificador abre y cierra cada
ejecución y cada trabajo cuenta sus pasos). Si la federación está en pausa, las actas lanzadas a mano quedan pedidas
para cuando acabe (no se la saltan) y la tarjeta enseña hasta cuándo y por qué. Las esperas largas de los trabajos van
a trozos de un minuto mirando el reloj real (`WallClockDelay`): con el equipo suspendido el temporizador de .NET no
avanza y una pausa de 30 minutos podía alargarse toda la noche.
Solo entra el administrador: `POST /api/admin/login` con el usuario del rol `Admin`, que se crea al arrancar a partir
de `Admin:UserName` y `Admin:Password`. La contraseña va en user-secrets, nunca en appsettings:

```bash
dotnet user-secrets set "Admin:Password" "<contraseña>" --project src/Atilen.Api
```

Si se cambia el secreto, la contraseña guardada se sustituye en el siguiente arranque. Todo `/api/admin/*` exige ese
token (claim `admin`). Cada acceso (también los fallidos) y cada escritura que sale bien quedan en el registro de
actividad, que se ve en la pestaña «Registro de actividad» de /jobs (ver [*Datos personales*](datos-personales.md)).

En el piloto y en publicación (`Admin:RequireMfa`; lo apagan `appsettings.Development.json` y
`appsettings.FakeDatos.json`) el login tiene un segundo paso con una app de autenticación TOTP (Microsoft
Authenticator): tras la contraseña, `POST /api/admin/login` no da el token sino un billete de 5 minutos, y el token
llega con `POST /api/admin/login/mfa` y el código de 6 cifras. La primera vez el login enseña además el QR (y la clave
para escribirla a mano); el primer código bueno deja la app dada de alta y el QR ya no vuelve a salir. Las contraseñas
y los códigos falsos cuentan para el bloqueo (5 fallos seguidos, 15 minutos; sin bloqueo en desarrollo ni en datos
falsos) y un código ya usado no vale.
Si se pierde el móvil, `Admin__ResetMfa=true` (`TT_ADMIN_RESET_MFA` en `.env.production`, o en `.env.pilot` en el
piloto) cambia la clave al arrancar y el siguiente login vuelve a enseñar el QR; después hay que volver a ponerlo en
`false`.
Con el segundo paso activo, `Admin:Password` puede no cumplir las reglas de contraseña de las cuentas: el
administrador se crea igual (con un aviso en el log), porque sin el código de la app no basta con la contraseña.

**Visor de solo lectura.** Con su token, el administrador ve todo lo que vería una cuenta y lo interno de cada plantilla
(plantillas privadas aunque el equipo no tenga licencia, actas internas, estadísticas, lesiones, sugerencias, previa,
fichas de jugador, vídeos y el buscador con todas las plantillas): `ICurrentUser.IsAdmin` cuenta en `SquadAccess.CanView`
e `IsInsiderAsync`, en `LicenseGate` (sin crear licencias de prueba al mirar) y en `VideoAccess` (nivel `Admin`). Nunca
es gestor (`IsManagerAsync` sigue en falso) y la política por defecto solo le deja GET/HEAD: cualquier escritura de las
rutas de las cuentas le da 403, y las rutas de la cuenta propia (`/me`, `/api/squads/mine`) no tienen nada que darle.
El frontal usa su sesión para leer cuando no hay una cuenta abierta y lo indica con una banda «Modo administrador».

## Aciertos de la previa

Cuánto acierta la previa no se calcula al leer: lo guarda el trabajo `preview-accuracy`
(`RefreshPreviewAccuracyCommand`, `Infrastructure/Stats/PreviewAccuracyWorker`) en la tabla `MatchPreviewChecks` de la
base de cada entorno, una fila por partido jugado (`Domain/Matches/MatchPreviewCheck`): liga, temporada, jornada, el
resultado, lo que daba la previa (`PreviewPick`, su probabilidad y el resultado exacto más probable), si acertó y
cuándo cambió. Sin claves ajenas a propósito: la copia de los datos reales no borra un partido que use el entorno.

- **Qué rehace.** Cada pasada recorre todas las ligas y temporadas con `PreviewChecks` (la misma previa de la pantalla
  del partido, solo con lo jugado antes de su inicio) y guarda solo lo que cambia: los partidos recién jugados, los de
  después de un resultado corregido (su previa ya sabe otra cosa) y quita los que dejan de estar jugados. Es una pasada
  en memoria por temporada, sin llamadas a ninguna web.
- **Cuándo.** En cuanto `real-data` copia partidos cambiados, es decir, después de cada descarga de la jornada de las
  ligas (`football-data`) o de actas cerradas (`official-sheets`, `weekly-sheets`), que traen resultados nuevos o
  corregidos (`JobScheduler.Chain`: si ya está en marcha, se repite al acabar). También poco después de cada arranque
  (`RunAtStartup`: lo guardado sigue a la fórmula de la previa), cada 6 horas por si acaso y a mano desde /jobs. Sin
  cambios no deja ejecución en el historial, salvo si se lanzó a mano.
- **Lo que deja.** El resumen dice qué ligas y jornadas ha tocado («8 nuevos: 1ª AsturFútbol J14 (8 partidos);
  temporada 2026/2027: acierta el 52 % de 1.154») y «Descargas en directo» enseña cada liga al acabarla. Lo público
  (`/api/league/preview-accuracy`) se lee de la tabla con la etiqueta de caché `aciertos-previa`, que se renueva al
  guardar. Con `teamId`, la misma foto cacheada (con un índice por equipo) da lo de cada equipo pedido: el frontal pide
  los del usuario para ponerlos delante en la pestaña de la liga y en la tarjeta de los paneles.
- **En /jobs.** La pestaña «Aciertos de la previa» (`GET /api/admin/preview-accuracy`) enseña la temporada elegida liga a
  liga y jornada a jornada, con lo que falta por contar (partidos jugados sin contar o con otro resultado que el
  contado), y lanza el trabajo.
