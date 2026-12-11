# Datos de fútbol

## Ligas, grupos y proveedor de datos

Cada **competición** es una liga concreta (categoría + grupo) con su nivel y su propia temporada activa:

| Nivel | Competiciones (temporada 2026/27) |
|---|---|
| `National` | 1ª RFEF, 2ª RFEF, 3ª RFEF |
| `Regional` | 1ª AsturFútbol, 2ª AsturFútbol · Grupos 1-2, 3ª AsturFútbol · Grupos 1-4 |
| `Professional` | Primera y Segunda División (desactivadas por defecto) |
| `Cup` / `Youth` | Copa AsturFútbol, División de Honor juvenil (desactivadas por defecto) |

Cada liga tiene además su **ámbito** (`Territory`, `Competitions.TerritoryId`): Nacional (profesionales, RFEF y sus
copas) o el de su comunidad. Nacional y Asturias vienen de serie y una comunidad nueva se crea sola la primera vez que
se sincroniza una liga suya. Se elige ámbito → liga/grupo → equipo (`GET /api/competitions`,
`GET /api/teams?competitionId=`). La plantilla de un equipo no se crea a mano: nace, con las fichas publicadas, cuando
un técnico canjea su nombramiento o cuando el club la abre (`POST /api/clubs/me/teams/{teamId}/squad`). La comparativa
"frente a la liga" se hace siempre contra la competición del equipo.

`IFootballDataProvider` devuelve instantáneas (ligas con su temporada, equipos, partidos, clasificación y
plantillas); `SyncSeasonCommand` las vuelca al dominio de forma idempotente, liga a liga (un fallo en una
no impide sincronizar las demás). Se elige en `appsettings.json` → `FootballData:Provider`:

- **`futbolasturiano`** (por defecto): lee la API REST pública de [futbolasturiano.es](https://www.futbolasturiano.es)
  (WordPress + SportsPress; su `robots.txt` permite el acceso y se respeta un ritmo de una petición cada 150 ms
  identificándose con un User-Agent propio). Mapeo:
  - ligas y grupos → taxonomía `sp_league` (clasificadas por nombre con `LeagueClassifier`); temporada → `sp_season`
    (`FootballData:FutbolAsturiano:Season`, vacío = la más reciente);
  - equipos → `sp_team` por liga/temporada, con escudo embebido, más los que aparezcan en el calendario sin etiquetar;
  - partidos → `sp_event` (jornada `day`, goles en `results`; sin resultado = programado). La fecha real es `date`
    (hora peninsular, `FootballData:FutbolAsturiano:TimeZone`); `date_gmt` se queda a menudo con la fecha provisional
    del calendario (domingo a las 12:00) y no se usa;
  - **partidos ocultos por la API**: WordPress marca como "programados" (`future`) los partidos cuya fecha de
    publicación aún no ha llegado, y la API pública no los devuelve aunque la web los muestra. Afecta a la jornada en
    curso (se publica el domingo a las 12:00) y, en algunas ligas como 3ª AsturFútbol, a casi todo el calendario
    futuro. La cabecera `X-WP-Total` sí los cuenta, y cada liga ocupa un bloque de ids consecutivos, así que los
    huecos del bloque son exactamente esos partidos: se leen de su página pública (`/?p={id}`, con AngleSharp) para
    sacar jornada, fecha y hora, equipos, resultado y campo (`HiddenEventPlanner`, `EventPageParser`). Cada página
    tarda segundos, así que los ya guardados se reutilizan, solo se releen los que se juegan en los próximos
    `HiddenEventRefreshDays` días (hora definitiva, resultado) y las lecturas nuevas tienen un tope por liga
    (`HiddenEventPagesPerLeague`); el resto llega en las siguientes sincronizaciones, empezando por las jornadas
    más próximas. `RecoverHiddenEvents = false` lo desactiva;
  - clasificación → `sportspress/v2/sp_table` (`data` por id de equipo);
  - plantillas → catálogo completo de `sp_player` agrupado por `current_teams` (una descarga por sincronización).
    La web publica plantillas en 1ª/2ª/3ª RFEF y 1ª AsturFútbol; en 2ª y 3ª AsturFútbol no, por lo que ahí la
    plantilla nace vacía y el cuerpo técnico añade las fichas a mano.
  - Qué se sincroniza: `IncludeNational`, `IncludeRegional`, `IncludeProfessional`, `IncludeCups`, `IncludeYouth`
    y, para afinar, `IncludeLeagueIds` / `ExcludeLeagueIds` (ids de `sp_league`).
  - Una sincronización completa (10 ligas) son ~110 peticiones a la API más las páginas de partidos ocultos: la
    primera, con la base de datos vacía, tarda varios minutos; las siguientes, uno o dos.
  - A veces la web lleva a otra página (publicidad, una noticia u otro partido) con un 200 en vez de lo pedido: los
    datos tienen que quedarse en `/wp-json/` y empezar como JSON, y cada página tiene que ser la de su entrada. Si no lo
    son, se vuelve a pedir como cualquier fallo de la web (3 intentos, con 2 y 4 segundos de espera) y de la otra
    página no se lee nada; si sigue igual, la pasada falla diciendo adónde la mandó.
- `fake`: tres ligas ficticias generadas en memoria (sin red), con plantillas solo en dos de ellas.
- `jsonfiles`: lee `competitions.json`, `competitions/{id}/{teams,matches,standings}.json` y
  `rosters/{teamId}.json` de `FootballData:JsonFiles:Directory`. Ideal para enchufar un scraper externo.

El worker `FootballDataSyncWorker` sincroniza cada `SyncIntervalMinutes` minutos (60 por defecto) contados desde la
última ejecución guardada en `JobRuns`: arrancar la API **no** vuelve a sincronizar si no ha pasado ese tiempo.

Qué descarga cada pasada está en la tabla `FootballSyncSettings` (editable en `/jobs`, `GET/PUT /api/admin/football-sync`):

- **Jornada en curso** (por defecto): los partidos de hoy menos `DaysBack` a hoy más `DaysAhead` (3 y 4: de miércoles a
  miércoles), pidiendo a `sp_event` solo esas fechas (`after`/`before`), más las clasificaciones. Los equipos solo se
  piden si aparece uno nuevo y las plantillas solo si `RostersInRound`. De los partidos ocultos solo se releen los ya
  guardados de esas fechas que han empezado o empiezan en 6 horas y aún no tienen resultado.
- **Temporada completa**: lo de siempre (calendario entero, búsqueda de partidos ocultos nuevos, equipos y
  plantillas). La pasada automática lo es cada `FullSyncEveryDays` días (7; 0 = solo a mano) o siempre, si así se fija.
- A mano (`POST /api/admin/football-sync/run`): jornada en curso, unas fechas (hasta 366 días) o temporada completa,
  de todas las ligas o de las elegidas, con o sin plantillas. Cada ejecución guarda su alcance en `JobRuns`.

**Si la web cambia y se lee mal, no se toca lo guardado.** La descarga solo da de alta y actualiza (nunca borra), pero
una página que se lee mal podría dejar datos malos o pasar por buena sin traer nada. `Sync/SyncGuards.cs` comprueba,
antes de escribir, lo que delata que se está leyendo mal; entonces deja la liga como estaba, la ejecución termina con
errores y el administrador recibe el aviso (ver *Avisos al administrador* en [*Trabajos*](trabajos.md)):

- ninguna liga en la web habiendo ligas guardadas (la ejecución falla);
- una liga sin partidos cuando había partidos guardados en lo que se pide (la temporada o las fechas de la jornada);
- más de la mitad de los partidos con equipos que no están en la liga (unos pocos se saltan, como siempre);
- la clasificación vacía habiendo filas guardadas, o la mayoría de los equipos (con 3 o más comparables) con menos
  partidos jugados que lo guardado: los partidos y lo demás de esa liga se guardan, la clasificación se queda.

Lo mismo en los demás trabajos que leen estas webs: `league-zones` no borra las plazas de una liga si la web deja de
marcar puestos y avisa si no puede leer ninguna liga; `committee-sanctions` no aplica una página que no trae ninguna
reunión, menos de la mitad de las guardadas o ninguna sanción habiéndolas (borraría las que faltan); y las actas con
goles en el resultado y ningún suceso no se dan por buenas a la semana (ver abajo).

## Temporadas

La temporada de la app (`SeasonYears`, p. ej. 2026/2027) es el dato padre: cada liga tiene su temporada (`Seasons.SeasonYearId`)
y de ella cuelgan partidos, clasificaciones, plantillas y actas. `GET /api/seasons` las lista con la actual marcada y la
elegida viaja en la cabecera `X-Season` (id o nombre, `2025-2026`); sin ella, la actual. Las pasadas solo se consultan
(`season.closed` al editar). La sincronización crea
la temporada nueva y la hace actual; el administrador puede cambiarla con `PUT /api/admin/seasons/{id}/current`.

## Acta pública: asturfutbol.es

Cada partido tiene un **acta pública** (alineaciones, cambios con minuto, goles y tarjetas), igual para todos, y
además el **acta interna** que lleva el cuerpo técnico de cada club (privada). El acta pública sale solo de la
federación (`OfficialSheets:Sources` = `asturfutbol`; `SyncOfficialSheetCommand`, fuentes en
`Application/OfficialSheets/PublicSheetSources.cs`). El acta guarda de qué web salió (`Provider`, `SourceUrl`). Antes
de acceder a la web se consulta SQL: las actas completas no se vuelven a descargar.

Si alguna vez se guardaron actas de una web que ya no está en `OfficialSheets:Sources`, siguen en la base pero
**ocultas**: el almacén solo devuelve las de las webs configuradas, y la descarga las sustituye por la de la federación
en los partidos de equipos con plantilla.

El proceso en segundo plano (`OfficialSheetSyncWorker`, trabajo `official-sheets`) atiende primero las actas que piden
los usuarios al abrir un partido, después las pedidas desde `/jobs` o puestas en cola por `weekly-sheets` (tabla
`SheetDownloads` de la base de datos reales, que sobrevive a los reinicios y por la que los demás entornos piden las
suyas) y, cada `BackgroundScanMinutes` desde la última pasada guardada, planifica en lotes de `BackgroundBatch` los
partidos jugados de equipos con plantilla en la app que siguen sin acta o toca refrescar. El frontal consulta nuestra
API y su botón «Consultar datos guardados» no fuerza el scraper.

Mientras futbolasturiano.es no publica el resultado, el partido lleva el del acta que ha cerrado el árbitro
(`SyncOfficialSheetCommand`), salvo si la liga lo da por aplazado o cancelado; la descarga de la liga lo sustituye por
el suyo en cuanto lo trae (puede ser de despacho) y nunca lo borra.

### asturfutbol.es

La web de la RFFPA ([asturfutbol.es](https://www.asturfutbol.es)) no tiene API: `AsturfutbolOfficialSheetProvider` lee
sus páginas (`Infrastructure/OfficialSheets/Asturfutbol`, AngleSharp). **De esta web solo se descargan las actas (con
el calendario y las jornadas para localizarlas), la página de sanciones del comité de competición** (trabajo
`committee-sanctions`, `CommitteeSanctionsWorker`) **y, cuando lo pide el cuerpo técnico de una plantilla, la lista de
jugadores de su equipo** (ver *Fichas de la federación en la plantilla*): ni la ficha del equipo, ni la de cada jugador
con sus estadísticas, ni campos, ni escudos, porque bloquea la IP si se le pide deprisa. Particularidades:

- Las páginas son públicas pero exigen una cookie de sesión: la primera petición redirige a `/pnfg/NLogin`, que la fija
  y devuelve a la página pedida (`AsturfutbolClient` conserva las cookies y controla cada redirección). Sin cookie
  responde una página vacía ("No se ha aceptado el cookie"). Las páginas no declaran charset (ISO-8859-1).
- Todas las lecturas de la federación (calendario, jornadas, actas, sanciones y listas de jugadores) pasan por el mismo control.
  `FederationHttpCache` guarda páginas y respuestas 404 durante `CacheHours` (24) y los fallos durante
  `FailureRetryMinutes` (60); también reserva la URL para impedir descargas simultáneas entre procesos.
  `FederationRequestStates` guarda los contadores, la tanda en curso y la pausa global. Sobreviven a reinicios y se
  comparten entre instancias conectadas a la misma SQL.
- La web corta la sesión en la petición 14 de una tanda seguida e ir deprisa bloquea la IP unas horas. Valores de
  `appsettings.json` (`OfficialSheets:Asturfutbol`): una petición cada 20 s (`RequestDelayMs`), como mucho 24 por hora
  (`MaxRequestsPerHour`; los contadores usan horas UTC) y sin tope diario (`MaxRequestsPerDay = 0`), en tandas de 12
  (`MaxRequestsPerBurst`) con 30 minutos de descanso (`BurstRestMinutes`) y una sesión nueva en cada tanda. Cada
  redirección cuenta como una petición.
- Una página vacía (sesión perdida) se repite una vez con sesión nueva al cabo de 60 s (`RejectionRetries`,
  `RejectionRetrySeconds`); si sigue vacía, la web queda en pausa 30 minutos (`RetryPauseMinutes`), el doble con cada
  rechazo seguido, hasta 6 horas (`MaxRetryPauseHours`). Solo un 403/429 o una página de bloqueo explícita cuentan
  como bloqueo y pausan todo `BlockedPauseHours` (24); un 5xx o un `Retry-After` pausan al menos `FailureRetryMinutes`
  (60) y se respeta un `Retry-After` mayor. Fuera de eso no hay reintentos HTTP inmediatos. Estos límites son
  configurables, no un umbral garantizado por la federación. `OfficialSheets:Enabled=false` desactiva las descargas y
  permite seguir consultando los datos guardados.
- Los marcadores llevan dígitos ofuscados (clases `fa-N` y `<span>` ocultos con cifras señuelo): no se usan; los
  goles se cuentan por goleador y el resultado del partido es el de futbolasturiano.es (o, mientras no lo publica, el
  de esos goles del acta cerrada).
- Localización de un acta (`OfficialSheetLocator`): la competición se busca por nombre en los desplegables del
  calendario (`NFG_CmpJornada`, con alias para "Tercera Federación" = 3ª RFEF) y se guarda en `Season.OfficialRef`
  como `competición/grupo/temporada`; la jornada (`NFG_CmpJornada?...&CodJornada=`) lista los partidos con el botón
  del acta (`CodActa`), que se emparejan con los nuestros por parecido de nombres de equipo (`TeamNameSimilarity`:
  palabras significativas y letra del filial) y quedan guardados en `Match.OfficialRef` (y los códigos de equipo en
  `Team.OfficialRef`) para no volver a buscarlos.
- **Árbitro designado** (`MatchOfficialsSync`, último paso del trabajo «Árbitros y cuerpos técnicos»): la misma página de
  la jornada trae bajo cada partido `Árbitro: APELLIDOS, NOMBRE` en cuanto la federación lo designa. Para los partidos de
  los próximos 6 días de las ligas que publica la federación se relee la jornada (como mucho una vez cada 6 horas:
  `FederationHttpCache.FetchedAt`, dentro de los mismos límites) y se guarda en `RefereeDesignations` (base de datos
  reales, copiada a cada entorno), aparte de `MatchOfficials`: una designación no es una actuación y no cuenta en las
  cifras ni en las notas. Si cambia, se cambia; si desaparece, se retira. El acta pública la enseña en un partido por
  jugar («Equipo arbitral designado» o «Aún sin designar»); en uno jugado, el equipo arbitral leído o, sin él, el
  árbitro que trae el acta.
- Lectura del acta (`AsturfutbolPages.ParseSheet`): titulares y suplentes por equipo con dorsal, sustituciones (fila
  "entra" / fila "sale" con el minuto), tarjetas (por la imagen `tarj_amar` / `tarj_roja`) y goles (tipo por el título
  del icono: normal, penalti, propia puerta; se atribuyen al equipo del goleador). Los minutos jugados se calculan:
  titular desde el 0, suplente desde su entrada, hasta la sustitución, la expulsión o el final
  (`OfficialSheets:Asturfutbol:MatchLength`). Los nombres vienen como "APELLIDOS, NOMBRE" y, en menores, a veces solo
  el nombre de pila.
- Cuándo se consulta (`SyncOfficialSheetCommand`, `OfficialSheetRefresh`): solo si faltan datos de un partido jugado.
  Las actas pendientes se comprueban como mucho una vez al día y las **provisionales** (alineaciones sin goles,
  cambios ni tarjetas porque el árbitro aún no ha cerrado el acta) cada 6 horas; a los 7 días del partido se dan por
  buenas tal como estén (un 0-0 sin cambios ni tarjetas existe), salvo si el resultado tiene goles y el acta ningún
  suceso: o el árbitro no la ha cerrado o la página ha cambiado y no se leen, así que se sigue mirando hasta los 30
  días (`OfficialSheetRefresh.EmptyLimit`). Si en una pasada salen 3 o más así, la ejecución termina con errores y
  avisa al administrador. Una vez cerrada, se conserva sin volver a buscar
  correcciones externas. `refresh` y `force` se aceptan por compatibilidad, pero no saltan SQL ni los límites. El
  worker planifica leyendo SQL cada 60 minutos, con lotes de hasta 60 partidos, y descarga progresivamente dentro del
  presupuesto de cada web. `Unavailable` indica que no se localiza el partido (liga sin correspondencia, nombres muy
  distintos).
- **Acta sin cerrar a la vista**: mientras el árbitro no la cierra, la API lo dice allí donde sale el acta o su
  resultado, para que la app lo marque («Acta sin cerrar por el árbitro») y la marca se quite sola al cerrarse.
  `GET /api/matches/{id}/official-sheet` trae con `Provisional` `nextCheckAt` (última consulta + 6 h,
  `OfficialSheetMapper.NextCheck`); los `MatchDto` de la jornada de la liga, de los partidos del equipo y de la
  plantilla, de la agenda (solo los ya empezados) y del acta interna traen `officialSheetProvisional`
  (`IOfficialSheetStore.GetProvisionalMatchIdsAsync`, sin cargar las actas; `null` donde no se mira), y el análisis del
  vídeo, `officialSheetProvisional`. En «Descargas en directo» la fila terminada sale como está ahora su acta
  (`SheetDownloadStatus.Effective`): `provisional` («Sin cerrar», con `sheetCheckedAt` y `sheetNextCheckAt`) aunque se
  descargara como `done`, y `done` en cuanto se cierra; la pasada en segundo plano deja en su registro cada acta que el
  árbitro aún no ha cerrado y cada una que acaba de cerrar, y lo cuenta en el resumen de la ejecución. La vuelta cada
  6 horas es automática en los partidos de equipos con plantilla; en los demás, al abrir el partido con sesión cuando
  ya toca, o con la cola semanal.
- Comparador (`CompareMatchSheetCommand`, `SheetMatcher`): cada línea oficial del equipo de la plantilla se empareja
  con una ficha por las palabras del nombre (sin orden ni tildes) y, en caso de duda, por el dorsal; se comparan
  presencia, titularidad, minutos, goles y tarjetas (el acta oficial no recoge asistencias, tiros ni paradas) y se
  listan las líneas oficiales sin ficha para que el cuerpo técnico las añada. Está desde la hora del partido, como el
  acta interna: mientras falta el acta oficial, la web lo dice. Al cerrarse, `official-sheet-alerts` avisa a los dos
  equipos con lo que dice el comparador (ver [*Dominio*](dominio.md)).

### Fichas de la federación en la plantilla

«Importar fichas de la federación» («Proveedor de datos», en la gestión de la plantilla) trae las fichas de la
**federación de la comunidad del equipo** (`FederationDirectory.CommunityOfTeamAsync`: la que eligió el club en
Configuración, la provincia de su ficha, su liga o Asturias), no la del ámbito de la liga: la 3.ª RFEF es del ámbito
nacional pero sus fichas las publica la federación asturiana.

- Una fuente por federación (`Application/Abstractions/Federations/IFederationRosterSource`: `Community`, qué
  categorías publica y si conoce al equipo); hoy solo `AsturfutbolRosterSource`. Una federación nueva es una clase más
  registrada en `AddInfrastructure`; sin fuente para la comunidad, la pantalla lo dice (`NoSource`) en vez de importar.
- `FederationRosterTargets` resuelve la plantilla (solo su cuerpo técnico vigente), el equipo, su liga de la temporada,
  la comunidad y la fuente, y por qué no se puede: `NoSource`, `PastSeason` (solo la temporada en curso),
  `NotPublished` (1.ª y 2.ª RFEF no salen en asturfutbol.es) o `TeamNotLinked` (sin `Team.OfficialRef` de la federación,
  que se guarda al descargar el acta de uno de sus partidos).
- asturfutbol.es: **una petición por equipo**, la página del equipo (`NFG_VisEquipos?cod_primaria=1000119&Codigo_Equipo=`),
  con su tabla «Jugadores (N)» de nombres «APELLIDOS, NOMBRE» (`AsturfutbolPages.ParseTeamPlayers`); la ficha de cada
  jugador (`NFG_EstadisticasJugador`) no se pide: no trae la posición y serían decenas de peticiones. Pasa por
  `AsturfutbolClient` con sus pausas, tandas y caché: la consulta reutiliza la página de la última hora y el alta la del
  día. Si la web está en pausa o se llegó al tope, 503 `federation_roster.busy` con la hora a la que volver a intentarlo.
- Comparación (`FederationRosterComparison`): la misma persona nunca tiene dos fichas (`PersonName.SameAsSheet` y
  `SheetMatcher.SurnameScore` ≥ 0,7: sin tildes, con un apellido, nombre abreviado o de siempre; otro segundo apellido
  es otra persona). Una ficha publicada enlazada solo cuenta si encaja con una sola persona de la federación; con varias
  candidatas se resuelve por descarte y lo que queda va a `unclear`. Quien encaja con una ficha «De baja» va a `left`
  (se reincorpora, nunca se duplica). La federación no publica posiciones: se propone la de su ficha publicada si encaja
  con una sola y el cuerpo técnico elige el resto (obligatoria). Sin dorsal: el de cada partido sale del acta.
- El alta vuelve a leer y comparar, añade solo nombres que siguen entre los nuevos (`Squad.AddFederationPlayer`, con
  `Source = Federation` y su ficha publicada si la había), pasa las lesiones abiertas (`InjuryCarryOver`) y guarda.
