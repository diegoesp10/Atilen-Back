# Dominio

- **Cuentas**: una cuenta es de **jugador** (`Player`, con posición y fecha de nacimiento; solo mayores de edad, porque
  la app es de categoría absoluta), de **cuerpo técnico** (`Coach`) o de **club** (`Club`). Identity guarda las
  credenciales; el JWT lleva el tipo de cuenta y el id del perfil (`account_type`, `player_id` / `coach_id` / `club_id`)
  y la huella de la sesión (`sst`): al cambiar la contraseña, los tokens anteriores dejan de valer.
- **Cuentas sin club**: un jugador o un entrenador puede darse de alta sin código (`independent = true` en el alta; el
  jugador da su nombre y su posición, el entrenador su nombre) y trabajar sin pertenecer a ningún club. El jugador no
  tiene ficha hasta que entra en uno, con el código personal o el de acceso que le den, como cualquier cuenta; lo
  interno de un club solo lo ve con un pase. Paga su **licencia individual** (`AccountLicense` con `Holder` = `Player`
  o `Coach`; conceptos `IndividualPlayer` e `IndividualCoach`, con los precios editables en /jobs): un mes de prueba
  (una vez por cuenta) y después por meses o por años. Si le cubre la licencia de un club no la necesita
  (`CoveredByClub`) y la que siga renovándose se cancela aparte. Nunca abre los datos privados de un equipo: cubre sus
  **herramientas propias**, que también tienen los jugadores y técnicos con club: el **seguimiento** (`Follow`: un
  equipo o la ficha publicada de un jugador, con una nota que solo ve quien sigue; hasta 100) y, el entrenador, su
  **biblioteca** (`Exercise` con `CoachId` en lugar de `SquadId`; copia ejercicios a la de su plantilla y desde ella),
  su **planificación** (`PlannedSession`: sesiones con ejercicios, sin plantilla, jugadores ni asistencia) y la
  **previa** de cualquier partido. Cuánto acierta la previa es público (`/api/league/preview-accuracy`): solo cuentas de
  los partidos ya jugados, sin las razones ni los datos de cada previa. Lo calcula el trabajo `preview-accuracy` y lo
  guarda partido a partido (ver [*Aciertos de la previa*](trabajos.md#aciertos-de-la-previa)).
- **Titulaciones del cuerpo técnico** (`CoachQualification`, una fila por titulación, hasta 30 por técnico): cada
  técnico (entrenador, ayudante, fisio, delegado...; también sin club) escribe las suyas en su perfil, como en un
  currículum: tipo (`CoachingLicense` título de entrenador, `OfficialStudies` estudios oficiales, `Postgraduate`,
  `Course`, `Other`), título, dónde la hizo, años de inicio y fin (de 1950 a este año, o «la estoy cursando», sin año de
  fin) y detalles. Puede adjuntar el documento que la acredita (`QualificationDocument`, tipo propio en la misma fila
  con columnas `Document_*`: PDF, JPG, PNG o WebP de hasta 10 MB, con la firma del fichero comprobada; uno por
  titulación, el nuevo sustituye al anterior y borra su fichero), guardado en `QualificationDocuments:Directory`, que
  nadie sirve en abierto. **De entrada solo la ve él**: pública (`IsPublic`), sale en su perfil para cualquier cuenta con
  sesión; el documento, solo si además lo enseña (`ShowsDocument`), porque un título suele llevar el DNI. Lo privado se
  responde como si no existiera (404). Atilen no comprueba que las titulaciones sean verdad. Borrar al técnico borra
  sus titulaciones en cascada.
- **Escudos siempre propios**: `Team` no guarda ninguna URL de terceros; solo `CrestKey`, el archivo
  "{id}-{versión}.{ext}" de `Crests:Directory` que la API sirve en `GET /api/teams/{id}/crest?v=` (la versión cambia
  con cada escudo nuevo e invalida la caché). La sincronización de datos descarga el escudo que publica el proveedor al
  crear el equipo; el club puede sustituir el de sus equipos; y para el resto está la importación por URL de
  administración (nunca desde asturfutbol.es). Con `Crests:ClubUploadsOnly` (beta cerrada) solo valen los que suben
  los clubes: los demás ni se descargan ni se enseñan. Con `size` el escudo sale en miniatura PNG (64, 128 o 192 px;
  nunca se agranda) y sin el fondo blanco pintado alrededor (`CrestBackground`: si casi todo el borde de la imagen es
  blanco, ese blanco se vuelve transparente y el filo pierde el halo; lo blanco de dentro del escudo, cerrado por su
  contorno, se queda). Con la versión en la URL se puede guardar un año en caché; `r=` es la revisión de las miniaturas
  (`TeamCrests`), que se sube cuando cambia cómo se hacen para que el navegador no siga con las que ya tenía. Un equipo
  sin escudo muestra sus iniciales en el frontal.
- **Ficha del equipo** (`Team.Profile`): nombre oficial, sede, web, equipación y campo. Se conservan las que se
  descargaron de asturfutbol.es hasta el 22-10-2026; ya no se piden a la federación, de la que solo se leen las actas,
  las sanciones del comité y, a petición del cuerpo técnico, la lista de jugadores del equipo.
  `ITeamProfileProvider` solo da el enlace a la ficha del equipo en la federación. Las **medidas del terreno de
  juego** (`PitchLengthM` × `PitchWidthM`, en metros) no vienen de ninguna web: las apunta el club del equipo
  (`PUT /api/clubs/me/teams/{teamId}/pitch`) y las usa el analizador de vídeo en los partidos que se juegan en ese campo.
- **Club**: solo puede haber una cuenta por club (`NormalizedName` único) y, en la beta cerrada
  (`Registration:ClubInviteRequired`), solo se da de alta con una invitación del administrador (`ClubInvitation`), que
  fija para qué club es. Un club sin invitación la pide desde el formulario público `/piloto` (`PilotRequest`: nueva,
  contactada, invitada o descartada; al invitarla se crea la invitación de siempre para el equipo que elige el
  administrador y la solicitud ya no cambia). Darse de alta (con o sin invitación) no lo **verifica**: lo hace aceptar el correo que le
  llega al terminar el alta (*Verificar la cuenta*, igual que a técnicos y jugadores). Desde cuándo está verificado
  (`Club.VerifiedAt`) sale con su nombre en el buscador, en la lista y la ficha de sus equipos (`clubVerifiedAt`), en
  el catálogo y en su panel, y el frontal lo enseña con una insignia. Al darse de alta elige su nombre del
  **catálogo de clubes** (`GET /api/clubs/catalog`, `ClubCatalog`: los equipos del proveedor agrupados por las palabras
  significativas del nombre, primer equipo + filiales) y quedan vinculados todos sus equipos (`ClubTeam`; un equipo solo
  puede pertenecer a un club), que cubre su licencia. Puede añadir un filial que aparezca después, solo del mismo club
  del catálogo (si no, `club.team_not_filial`). Emite
  **CoachAppointment** (nombramientos): para un equipo y una temporada, con rol, nombre del técnico, un **código de
  acceso** de un solo uso y un periodo de validez que nunca pasa del final de la temporada. Un técnico se da de alta
  con un código (`RegisterCommand.AccessCode`) o sin club, y desde su cuenta canjea los que le den; al canjearlo entra
  en el cuerpo técnico de la plantilla del equipo (que se crea si no existe) hasta la fecha de validez. El club puede
  acortar, prorrogar (dentro de la temporada) o revocar el nombramiento; al revocarlo el técnico sale del staff. **El
  club gestiona el club, no las plantillas**: ve todo lo de ellas, como su cuerpo técnico, pero escribir en una
  plantilla (fichas, códigos, agenda, convocatorias, actas, lesiones, vídeos y su análisis) es solo del cuerpo técnico
  vigente (`Resolvers.SquadForStaffAsync`; al club se le responde 403 `squad.club_read_only`). Lleva los nombramientos,
  la licencia, la visibilidad de sus plantillas, los pases y su saldo, la taquilla y las notas a los árbitros, y consulta
  la agenda de todos sus equipos junta (`GetClubAgendaHandler`).
  **Redes sociales** (`Club.SocialLinks`, tipo propio `ClubSocialLinks` en la misma tabla con columnas `Social_*`): su
  web y sus perfiles de Instagram, X, Facebook, TikTok y YouTube, que pone solo la cuenta del club
  (`PUT /api/clubs/me/social-links`; ni el cuerpo técnico ni los jugadores tienen redes en su ficha). Cada campo admite
  el enlace del perfil (con o sin `https://`) o solo el usuario («@usuario»), y `SocialLinks.Check` lo guarda ya en la
  dirección https de su red (`https://www.instagram.com/usuario`, `https://x.com/usuario` —también desde
  twitter.com—, `https://www.facebook.com/usuario`, `…/profile.php?id=…` o `…/groups/…`,
  `https://www.tiktok.com/@usuario`, `https://www.youtube.com/@canal`, `…/channel/UC…`, `…/c/…` o `…/user/…`), sin
  lo que va detrás (`?igsh=`, `?s=`…). Se rechaza `http://` y cualquier otro esquema (`club.social_link_https`), otro
  dominio o algo que no es un perfil (una publicación, un vídeo, `youtu.be`: `club.social_link_invalid`) y, en la web,
  lo que no es una dirección con dominio (`club.website_invalid`; ni `localhost` ni una IP); los errores salen por
  campo. Salen en GET `/api/clubs/me` (`socialLinks`) y, para cualquiera, también sin sesión, en la ficha de cada uno de
  sus equipos (`clubSocialLinks` de GET `/api/teams/{id}`, null si no ha puesto ninguna).
- **Squad** (plantilla): el agregado central y el **límite de privacidad**. Es la plantilla de un equipo en una
  temporada (una por equipo y temporada) y agrega:
  - `SquadStaff`: miembros del cuerpo técnico con su rol (`HeadCoach`, `AssistantCoach`, `Delegate`, `Physio`,
    `Analyst`, `Other`), el nombramiento que los trajo y su `ValidUntil`: todas las comprobaciones de "es staff"
    (`Squad.IsStaff(coachId, today)`, `SquadAccess`) descartan a quien ha causado baja **o ha caducado**. Todos llevan
    la plantilla por igual, salvo abrirla hacia fuera (la visibilidad, dar y revocar pases), que es solo del primer
    entrenador vigente (`HeadCoach`) y del club: `Squad.CanGrantAccess`, `SquadAccess.CanGrantAccessAsync` y
    `Resolvers.SquadForGrantingAccessAsync`; al resto del cuerpo técnico se le responde 403 `squad.head_coach_only`. Si
    la plantilla no tiene primer entrenador vigente, solo lo hace el club. El detalle de la plantilla lo dice en
    `canGrantAccess`.
  - `SquadPlayer`: fichas de los jugadores, importadas de la plantilla publicada por el proveedor (`RosterEntryId`),
    traídas de la federación de la comunidad del equipo o añadidas a mano (`Source`: `Manual`, `PublishedRoster`,
    `Federation`; la migración `SquadPlayerSource` puso `PublishedRoster` a las que tenían `RosterEntryId`); sin nombres
    repetidos. Una baja pasa a «De baja» (`SquadPlayerStatus.Left`, `leftPlayers` del
    detalle): conserva todo lo que hizo, no entra en nada nuevo y se puede reincorporar. Cada ficha puede estar
    **vinculada** a una cuenta de jugador (`PlayerId`); un jugador solo está vinculado a una plantilla a la vez.
  - `Visibility`: lo interno (actas internas, estadísticas, agenda, lesiones, vídeos) solo lo ven su club, su cuerpo
    técnico vigente y sus jugadores vinculados (`Squad.CanBeViewedBy`, `SquadAccess`), además del administrador. Nace
    **Private** (nadie de fuera puede pedir nada; el club sigue pudiendo dar pases) y el club o el primer entrenador
    puede hacerla **Public**, que no enseña nada a nadie: solo deja que otras cuentas pidan al club un pase de cada partido.
  - Cada `SquadPlayer` tiene un `InviteCode` personal de 12 caracteres, inicialmente vacío. Lo genera un técnico vigente
    para esa ficha (el club no da códigos). El jugador se da de alta solo con ese código (no escribe su nombre: la
    cuenta se llama como la ficha), se consume al vincular y se invalida al regenerarlo, dar de baja o cambiar el nombre
    de la ficha. No hay código compartido de plantilla.
- **Competition** (liga = categoría + grupo, con `Level`, `Tier`, `Group` y `SortOrder`) → **Season**;
  **Team**, **RosterEntry** (plantilla scrapeada), **Standing**.
  - **Una persona, varias fichas.** La web publica a algunos jugadores dos veces, con distinto identificador y nombre
    («Lucas Paredes» y «Lucas Paredes Rivera»). Lo publicado se guarda tal cual y se concilia al leer: `PersonName.
    SamePerson` (mismo nombre de pila, con diminutivos y apodos, y lo demás del nombre corto en el largo, en orden) y
    `RosterPeople.Group` juntan las fichas de la misma persona, y la plantilla, la ficha del jugador, el buscador y la
    importación a la plantilla interna trabajan con personas (`RosterSummary.PeopleAsync`). Manda la ficha que tocó
    el club y, si no, la del nombre más completo. No se juntan dos fichas que salen en la misma acta (son dos
    jugadores) ni una que encaja con dos distintas («Mateo García» con «Mateo García Martínez» y «Mateo García Mazo»).
  - **Dorsales.** `RosterEntry` no lleva dorsal: en estas categorías cambia de un partido a otro y el «number» de
    futbolasturiano.es no se mantiene (se repite entre compañeros). El de cada jornada es el de la línea del acta
    oficial de ese partido (`OfficialSheetLine.ShirtNumber`); `RosterSummary` cruza las fichas con las actas en dos
    pasadas (por nombre y, para lo que el nombre deja en el aire, con el dorsal que más ha llevado cada ficha en lo
    ya cruzado) y `ShirtNumberUsage` saca de ahí los dorsales que ha llevado cada jugador, del más usado al menos y
    con su porcentaje (`RosterEntryDto.ShirtNumbers`). Sin dorsal fijo que confirme, `SheetMatcher` también cruza las
    fichas de una sola palabra («Guzmán», «Ogbogbodu») con la única línea libre que la lleva, los apodos en
    cualquiera de los dos lados y un segundo apellido distinto si el nombre de pila y el primer apellido coinciden. La ficha del equipo los agrupa por número y la del jugador los
    enseña; el perfil interno (`SquadPlayerProfileDto.ShirtNumbers`) usa el del acta interna de cada partido y, si
    no se apuntó, el del acta oficial. `SquadPlayer.ShirtNumber` sigue siendo el habitual que pone el cuerpo técnico
    (ya no se importa de la plantilla publicada).
- **Match**: partido sincronizado del proveedor, con resultado y estado (mientras la liga no publica el resultado,
  el del acta oficial cerrada: ver *Acta pública*). Sabe calcular resultado y
  puntos desde el punto de vista de cada equipo. `OfficialRef` guarda su acta en la federación una vez localizada
  (también `Season.OfficialRef` y `Team.OfficialRef` con los códigos de asturfutbol.es).
- **OfficialMatchSheet**: copia del **acta oficial** de un partido (asturfutbol.es): árbitro, marcador, una línea por
  convocado de cada equipo (dorsal, titular, minuto de entrada y salida, minutos jugados, goles, goles de penalti y en
  propia puerta, amarillas, roja) y los sucesos en orden (goles, tarjetas, cambios). `Pending` mientras la federación
  no publique las alineaciones; `Provisional` con las alineaciones pero sin cerrar el árbitro el acta (sin goles,
  cambios ni tarjetas); `Available` una vez cerrada.
- **MatchVideo**: vídeo de un partido subido por el cuerpo técnico de una plantilla (archivo en el almacenamiento,
  parte del partido, estado de la compresión) y su análisis (`MatchVideoAnalysis`). No se vende: de fuera se ve con un
  pase del partido (ver [*Licencias, pases y cobros*](licencias-pases-y-cobros.md)).
- **Jugadas destacadas** (`Domain/Highlights`, 06-12-2026): `HighlightClip` es el archivo, un tramo de 3 a 60 s de un
  `MatchVideo` que se recorta una sola vez aunque lo guarden varias cuentas (`Pending` → `Rendering` → `Ready` o
  `Failed`, con su portada en `HighlightPoster`); `Highlight` es la jugada en la biblioteca de una cuenta
  (`HighlightOwner`: técnico o jugador), con título, tipo (`HighlightKind`), origen (`Manual`, `Ojeador` o `Sent`, con
  quién la mandó) y hasta 11 protagonistas de la plantilla (`HighlightPlayer`). `CoveredByClubId` dice qué club la
  cubre (cuenta en su espacio y, en las de un jugador, en las que le cubre a la vez); null si la cubre la licencia del
  jugador o ya no la cubre nadie. `ReleaseClubCover` la pasa a la cuenta del jugador cuando deja el club (nunca las del
  técnico). Ver [*Vídeos de partido*](videos.md).
- **Jugadas adjuntas a las notas a los árbitros** (`Domain/Referees/RefereeRatingClip.cs`, 07-12-2026): hasta 5 por
  `RefereeRating` (tabla `RefereeRatingClips`, migración `RefereeRatingClips`), cada una con su `HighlightClip` (el mismo
  recorte que las jugadas destacadas: un tramo compartido no se recorta dos veces), si el árbitro acertó o se equivocó
  (`RefereeCallVerdict`), en qué decisión (`RefereeCallKind`: falta, penalti, fuera de juego, tarjeta, gol, mano u
  otra), el minuto del partido (0-150) y una explicación de hasta 280 caracteres con la misma lista de palabras
  prohibidas que el comentario. Son parte de la nota: se guardan con ella, públicas y definitivas; «No votado» no lleva.
  La administración puede retirar una (`HideClip`): se conserva, pero ya no se enseña ni se puede ver.
- **PlayerMatchPerformance**: una línea del acta por ficha y partido, registrada por un miembro del cuerpo técnico
  (`RecordedByCoachId`). `PerformancePolicy` decide quién puede registrarla (staff de la plantilla, partido de su
  temporada en el que juega su equipo, ya empezado) y `PerformanceStats.EnsureValid()` las reglas de los datos
  (minutos 0-120, coherencia tiros/tiros a puerta, dos amarillas ⇒ roja, sin minutos no hay acciones). Cada línea y
  los datos del equipo (`TeamMatchStats`) llevan `Revision`, que sube con cada cambio y es token de concurrencia en EF:
  `SheetVersion` («id».«revisión», `0` sin línea; con el id, porque una línea que se borra y se vuelve a crear empieza
  otra vez por la 1) es lo que lee y devuelve la web. `MatchSheetWriter` rechaza lo escrito sobre una versión que ya no
  es la de ahora si cambia lo guardado (409 `sheet.changed_meanwhile` / `team_stats.changed_meanwhile`), y dos guardados
  a la vez de la misma línea los separa la base (`DbUpdateConcurrencyException` → el mismo 409).
  **Se abre a la hora del partido** (Diego, 11-12-2026): `Match.HasStarted` (jugado, en juego o con la hora de inicio
  pasada, sin aplazar ni cancelar) y no el resultado, para ir rellenándola mientras se juega; antes,
  `sheet.match_not_started`. Lo mismo vale para los datos del equipo, el volcado del vídeo y las sugerencias del jugador
  (`PerformanceSuggestion`). Antes del partido, el acta del cuerpo técnico trae `OpensAt` (la hora de inicio): la web
  la prepara para el campo y la abre sola a esa hora, también sin conexión.
- **Aviso del acta oficial** (`AlertKind.OfficialSheetArrived`, `SyncOfficialSheetAlertsCommand`, trabajo
  `official-sheet-alerts`): cuando la federación publica cerrada el acta de un partido (`IOfficialSheetStore.
  GetClosedSinceAsync`, de los últimos 3 días y de las webs de actas permitidas), se avisa **por igual a los dos
  equipos**, al club y al cuerpo técnico vigente de cada uno que tenga plantilla en la app (`StaffAlerts`), con lo que
  dice el comparador (`SheetComparison`, la misma cuenta que el «Comparador»): coincide, tiene N discrepancias (enlace
  a `?tab=comparador`) o el acta interna sigue sin rellenar (enlace a `?tab=interna`, que se precarga con la oficial).
  Una vez por partido y equipo (clave `official-sheet:{partido}:{equipo}`); no se resuelve. En las notificaciones es
  el tipo «Acta oficial» del club y del técnico.
- **PerformanceRating**: la **nota** de cada línea se calcula solo con datos y se guarda al registrar el acta (también
  se recalcula si cambia la posición del jugador). Sin resultado (el acta se rellena desde la hora del partido) no hay
  nota: la línea se guarda con `Rating` null y la pone `SquadRosterReconciliation` tras la copia de los datos reales que
  trae el resultado (de la liga o del acta oficial cerrada); el resumen de la copia lo cuenta («N notas con el resultado
  que faltaba»). Parte de 6,0 y suma o resta por bloques, con pesos según la posición
  (un gol vale más a un defensa que a un delantero; la portería a cero, sobre todo a porteros y defensas):

  | Bloque | Qué cuenta |
  |---|---|
  | Ataque | goles y tiros a puerta |
  | Creación | asistencias y pases clave |
  | Defensa | entradas, intercepciones; para defensas y medios, portería a cero (60' o más) y goles encajados |
  | Portería | paradas; para porteros, portería a cero y goles encajados |
  | Disciplina | −0,3 por amarilla; −1,5 si hay roja |
  | Resultado | victoria +0,4, empate +0,1, derrota −0,3, proporcional a los minutos |

  Escala 3,0-10,0 con un decimal; sin minutos no hay nota. Las notas manuales de versiones anteriores se vacían en la
  migración `ResetManualRatings` y la API las recalcula al arrancar (`RecalculateMissingRatingsCommand`).
- **Exercise**, **TrainingSession** y **MatchCallUp** (`Domain/Trainings`): la rutina semanal del cuerpo técnico.
  La **biblioteca de ejercicios** es de la plantilla (nombre, tipo, minutos, descripción, material); cada sesión guarda
  su **copia** de los ejercicios (`TrainingItem`, en orden), así que cambiar o borrar uno de la biblioteca no toca lo
  ya preparado. Una **sesión** tiene tipo (semana, pretemporada, recuperación, preparación del partido, otro), hora,
  duración (15-300 min), lugar y notas; al crearla con repetición semanal se genera una sesión por día hasta la fecha
  tope (como mucho 60), unidas por `SeriesId`. Toda la plantilla activa entra como «cuenta con venir»
  (`TrainingAttendance`): el jugador con cuenta contesta antes de que empiece si va o no podrá ir (con motivo), queda
  cuándo contestó (`RespondedAt`, que lo que apunte después el cuerpo técnico no borra) y el cuerpo técnico pasa lista
  (vino, faltó, con motivo). La lista con nombres es del cuerpo técnico y del club: al jugador le llega solo su línea y,
  de los demás, el recuento (`AttendanceCountsDto`: `players`, `answered`, `confirmed`, `injured` y `trials`, sin
  nombres). Los **jugadores a prueba** (`TrialPlayer`) son gente sin ficha que viene a entrenar: el
  cuerpo técnico los apunta por su nombre, los mete en las sesiones a las que vienen (una línea de asistencia con
  `TrialPlayerId` en vez de `SquadPlayerId`) y, si les **hace ficha** (`Promote`), pasan a la plantilla como
  `SquadPlayer` y sus líneas de prueba se quedan a nombre de la ficha. La **convocatoria** de un partido
  (`MatchCallUp`, una por plantilla y partido, solo mientras el partido no ha empezado) lleva una línea por jugador
  (`CallUpEntry`: convocado o no y su firma); en borrador solo la ven el cuerpo técnico y el club y al **publicarla** se
  avisa a toda la plantilla por la campanita: el convocado la firma, el que no va se da por enterado. No hay «no puedo»
  para los partidos: la convocatoria la emite el cuerpo técnico y lo que cambie se habla con él. Si después cambia, solo
  se avisa a quien entra o sale, y su firma anterior se borra. Los avisos (`Alert`) son ya de cualquier cuenta (club,
  técnico o jugador): un «falto al entrenamiento» llega al cuerpo técnico vigente y al club del equipo.
  Entrenamiento y partido nunca se mezclan: `SquadEventKind` (`Training`/`Match`) dice qué es cada cosa en la agenda
  (`GET /api/squads/{id}/agenda`, que alimenta el calendario con las dos y marca con `done` lo ya realizado), y los
  avisos de convocatoria se llaman `MatchCallUp`/`MatchNotCalledUp` (migración `MatchCallUpAlertKinds`, que renombra
  los guardados). Al entrenamiento se cita a toda la plantilla; la convocatoria es solo de partidos. La **citación** llega
  al jugador con cuenta como aviso `TrainingCall` (`TrainingCalls`): uno por serie al crearla, otro si una sesión cambia
  de día, hora o lugar y otro si se anula; cada uno resuelve el anterior de la misma sesión o serie. No se firma.
  Cada aviso lleva a su sitio: los de convocatoria y el de sanción del jugador, a «Mis convocatorias», la pestaña de su
  agenda que solo tiene partidos (`/mi-agenda/convocatorias`, `CallUps.PlayerLink`; `/mis-convocatorias`, la de los
  avisos de antes, sigue valiendo); los de entrenamiento, al calendario (`TrainingCalls.Link`). En la configuración de las
  notificaciones (`PushKinds`) son tipos distintos: «Convocatorias de partido», «No convocado» y «Entrenamientos».
  Entrega de la convocatoria, como en un chat: cada línea lleva `SentAt` (un check: le llegó el aviso; solo con cuenta)
  y `SeenAt` (doble check verde: la abrió; firmarla también cuenta), con recuentos `sent`/`seen`. La app del jugador la
  marca vista al abrirla; el cuerpo técnico puede reenviarla a quien aún no la ha visto (migración `CallUpSeen`).
  En el frontal, la agenda de cada plantilla (calendario y «Lo próximo» con entrenamientos y partidos juntos) no es una
  pestaña de la plantilla: está en la **Agenda** del técnico (`/agenda?plantilla={id}`), en la del club y en la del
  jugador (`/mi-agenda`, la de su plantilla); el administrador la consulta en solo lectura con el botón «Agenda» de la
  plantilla (`/plantillas/{id}/agenda`). Los enlaces
  de los avisos (`/plantillas/{id}/agenda`, con `?sesion=` si son de un entrenamiento, y `/entrenamientos` en los viejos)
  siguen valiendo: el frontal los lleva a la agenda de cada cuenta. El panel del club y del técnico enseña lo próximo de
  cada plantilla.
- **Árbitros: «No votado».** `RefereeRating.Score` es opcional (migración `RefereeNoVote`): null es «No votado», la
  decisión del equipo de no puntuar, sin comentario pero con quién la tomó (club o técnico). Cuenta como contestado
  (sale de pendientes) y no entra en medias ni recuentos de notas (`noVotes` aparte). `PUT …/officials/{refereeId}/rating`
  admite `noVote: true`, y `POST /api/matches/{matchId}/officials/no-vote` lo aplica a todos los que falten. Los
  comentarios pasan por la lista de palabras prohibidas (`ForbiddenWord`, `ProfanityFilter`), que mantiene el
  administrador, y él puede retirar uno sin quitar la nota.
- **Árbitros: jugadas adjuntas** (07-12-2026). `PUT …/officials/{refereeId}/rating` admite `clips` (hasta 5): cada una
  es un tramo de 3 a 60 s del vídeo de **este partido que subió la plantilla del equipo que puntúa** (si no, 403
  `referee.clip_video_invalid`), con `verdict` (`Right`/`Wrong`), `call`, `minute` y `note`. `RefereeClipAttacher`
  reutiliza el `HighlightClip` del mismo tramo si ya existe y comprueba **antes de crear ningún recorte** que lo que el
  club aún no tenía contado cabe en el espacio de vídeo de ese equipo (`ClubVideoSpaceGuard`): si no cabe, ni recorte ni nota. El
  recorte va en el mismo guardado que la nota y lo corta el `HighlightRenderWorker` del servicio de vídeo en su
  siguiente vuelta (como mucho `Highlights:PollSeconds`, 30 s; la API es otro proceso y no lo despierta). Las notas dan
  `clips[]` (`RefereeClipDto`: estado del recorte, `hasPoster`, `hidden`) en `GET /api/matches/{id}/officials` y en la
  ficha del árbitro; las que llevan jugadas visibles entran también entre sus mejores notas. Se ven **sin cuenta** en
  el servicio de vídeo: `GET /media/referee-clips/{id}/stream` (302 al enlace firmado, `no-store`) y `…/poster` (JPEG,
  una hora de caché, para que una retirada deje de verse pronto); 404 si no existe o está retirada y 409
  `referee.clip_not_ready` mientras se prepara. Un recorte que usa una nota **nunca se purga** aunque ninguna biblioteca
  lo tenga (`IsInUseAsync`, FK `Restrict`) y cuenta en el espacio de su equipo una sola vez (`CountsForClubAsync`). La
  administración las revisa en `GET /api/admin/moderation/referee-clips` y las retira o vuelve a publicar con
  `PUT …/referee-clips/{clipId}/hidden`.
  **Añadirlas después**: el vídeo suele subirse días después de puntuar, así que `POST …/officials/{refereeId}/rating/clips`
  (`AttachRefereeClipsCommand`, con `clips`, `teamId` y `confirmed: true`) suma jugadas a la nota ya puesta con las
  mismas reglas y el mismo `RefereeClipAttacher`. Solo **quien la puso** (`RefereeRating.IsBy`: el club que la firmó o el
  mismo técnico, aún en el cuerpo técnico y con licencia; si no, 403 `referee.clips_author_only`), porque salen públicas a
  su nombre; entre todas, como mucho 5 (`ClipsLeft`, contando las retiradas; si no caben, 409 `referee.clips_no_room`
  antes de recortar nada) y sin nota o con «No votado», 409 `referee.clips_need_rating`. La nota y su comentario no
  cambian y las jugadas son tan definitivas como ella. `GET /api/matches/{id}/officials` da en cada miembro
  `myClipsLeft`: cuántas puede añadir aún la cuenta (0 si no es quien la puso).
- **Datos del equipo y sugerencias**: `TeamMatchStats` guarda lo colectivo de un partido que no trae el acta pública
  (posesión, córners, tiros, fueras de juego, faltas, goles a balón parado; a favor y en contra). La temporada
  marca cada partido con `leg` (1 = ida, 2 = vuelta contra ese rival, por el orden de las jornadas de todo el
  calendario, tenga datos o no) para comparar con un rival concreto. `PerformanceSuggestion` es lo que un jugador
  propone corregir de su línea del acta, que decide su cuerpo técnico.
- **Lesiones** (`PlayerInjury`, en `Domain/Squads`): como mucho una abierta por jugador, con su tipo y, según el tipo,
  sitio del cuerpo, lado, grado y cómo se produjo (catálogos `InjuryTypeDefinition` y `BodySite`, que mantiene el
  administrador: lo que ya se usa se retira, no se borra), dónde se lesionó (partido o entrenamiento), el alta con su
  día, las recaídas enlazadas y pruebas e informes privados (`InjuryDocument`, en `InjuryDocuments:Directory`). Las ven
  el club, el cuerpo técnico y el administrador; cada jugador, solo las suyas (los documentos, nunca el administrador).
  Las abiertas pasan a la plantilla de la temporada nueva y las crónicas de futbolasturiano.es dejan posibles lesiones
  (`InjuryProposal`) que no cuentan hasta que el cuerpo técnico las registra.
- **Sanciones**: los partidos de suspensión de jugadores y cuerpo técnico (5.ª amarilla, doble amarilla, roja) se
  calculan al leer con las actas de cada partido (`SuspensionCalendar`) y, para quien nombra, manda lo que publica el
  comité de competición (`CommitteeResolution`). Un sancionado no se puede convocar ni apuntar en el acta interna
  (`callup.player_suspended`, `sheet.player_suspended`).
- **Licencias, pases y taquilla** (`AccountLicense`, `MatchPass`, `ClubPayout`, `PassTransaction`, `MatchAttendance`,
  `OwnMatch`): ver [*Licencias, pases y cobros*](licencias-pases-y-cobros.md) y [*Taquilla*](licencias-pases-y-cobros.md#taquilla).
