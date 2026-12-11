# Licencias, pases y cobros

## Licencias

- `AccountLicense` (`Domain/Licensing`) es de un **club** (cubre sus equipos vinculados, con su cuerpo técnico y sus
  jugadores) o de una **persona**, jugador o entrenador: la **individual**, para sus herramientas propias cuando no le
  cubre la de un club; nunca abre lo privado de ningún equipo. Se cobra por partidas (`LicenseItem`): la de club, cada
  equipo de más (`Team`, desde el 09-12-2026: 2 €/mes o 20 €/año por equipo; la de club lleva el primero,
  `AccountLicense.IncludedTeams`, y `Club.BilledTeams` cuenta los demás; pensado para las canteras), cada licencia de técnico (`StaffSeat`, una bolsa del club que reparte entre sus equipos), las ampliaciones
  del espacio de vídeo de cada equipo (`StoragePack`) y las individuales. Lo que va aparte de la de club se lleva por
  cantidades (`LicenseAddOns`: técnicos, equipos y ampliaciones) y el precio del periodo es
  `LicensingSettings.SubscriptionPriceCents(item, interval, addOns)`.
- **Cobro al momento** (desde el 09-12-2026, `ClubLicenseBilling`): con un periodo pagado, lo que se añade (técnicos,
  equipos o ampliaciones) vale ya y se cobra en el acto con el método de pago guardado, la parte que queda hasta la
  renovación contando hoy (`AccountLicense.ProrationCents`: medio mes de un técnico de 2,50 € son 1,25 €); la renovación
  ya cobra el periodo entero. En la prueba no se cobra nada: entra en el primer cobro. Lo que se quita sigue pagado hasta
  la renovación (`NextStaffSeats`, `NextTeams`, `NextStoragePacks`). Antes de contratar, los equipos solo se apuntan
  (`ChangeTeams`); al contratar, la licencia sale con los equipos de más que tiene el club. El catálogo da
  `includedTeams` para que el frontal haga la misma cuenta, y la migración `IncludedClubTeam` quitó el primero de las
  licencias que ya existían. Las respuestas dicen lo cobrado
  (`chargedNowCents`) y el pago queda en `LicensePayments` (`LicensePaymentKind.StaffSeats`, `Teams` o `StoragePacks`).
- Empieza con una prueba, una sola vez por cuenta (la del club cuenta desde que vinculó su primer equipo); después es
  una suscripción mensual o anual que se renueva sola hasta cancelarla, con 3 días de cortesía mientras se cobra la
  renovación (`RenewalGraceDays`). Sin licencia vigente se pierde el acceso a lo privado (que se conserva), no a lo
  público: lo comprueban `RequireLicense(LicenseScope.Squad | Video | Player | Team)` en las rutas e `ILicenseGate`.
- Moneda, días de prueba (30), técnicos de la prueba (2), tope de técnicos por club (30), días de los avisos de
  caducidad (15 y 5), el espacio de vídeo (50 GB por equipo, ampliaciones de 50 GB, tope de 40 por equipo), las jugadas destacadas
  (`HighlightsPerPlayer`, 10 por jugador a la vez, y `HighlightsPerAccount`, 200 por cuenta) y los precios mensual y
  anual con IVA de cada partida son valores de partida de la tabla `LicensingSettings` (con `LicensePrices`), que cambia
  el administrador; valen para las altas y renovaciones nuevas.
- El jugador de un club con licencia también puede contratar la individual (06-12-2026): le sirve para guardar más
  jugadas destacadas de las que le cubre el club. Al entrenador cubierto por su club se le sigue rechazando
  (409 `license.covered_by_club`).
- **Espacio de vídeo por equipo** (desde el 02-12-2026; por equipo desde el 09-12-2026): cada equipo del club tiene el
  suyo, `IncludedStorageGb` (50 GB), también en la prueba, y el club lo amplía por bloques de `StoragePackGb`
  (`LicenseItem.StoragePack`, precio provisional 1,50 €/mes o 15 €/año) para un equipo concreto
  (`ClubTeam.StoragePacks`, `PUT /api/licensing/club/teams/{teamId}/storage-packs`, de 0 a `MaxStoragePacks` por
  equipo). Solo el club contrata o quita; el cuerpo técnico de cada equipo ve y gasta solo el de su equipo. La licencia
  paga la suma de las ampliaciones de todos sus equipos (`AccountLicense.StoragePacks`), que valen con la licencia
  contratada; quitar baja el espacio del equipo ya, nunca por debajo de lo que ocupan sus vídeos
  (`license.storage_too_small`, `ClubVideoSpace.EnsureTeamFitsAsync`), y se deja de pagar en la renovación. Al quitar un
  equipo se van sus ampliaciones. Al volver a contratar con el periodo aún pagado, las ampliaciones pasan a la
  suscripción nueva (`StoragePacksToCarry`). GB de 10⁹ bytes, como factura R2 (`StorageUnits`). En Stripe, la
  suscripción lleva una línea por cada partida que lleva aparte (`staff_seat`, `team`, `storage_pack`) y cada cambio a
  mitad de periodo deja en sus metadatos `last_change` (`staff_seats`, `teams` o `storage_packs`), que viaja en la
  factura y dice a qué apuntar el cobro (sin el metadato, técnicos); las suscripciones de antes reciben la línea de
  equipos en su siguiente cambio. Lo que ocupa cada equipo se cuenta en la base (`ClubVideoSpace`, `TeamStorageDto`):
  sus vídeos sin borrar, de todas las temporadas, más lo declarado por sus subidas abiertas sin caducar y los recortes
  listos de sus jugadas destacadas que tiene alguien a quien se los cubre el club (aunque se haya borrado su vídeo); un
  vídeo que no cabe en su equipo se rechaza aunque otro equipo tenga sitio. Ver [*Vídeos de partido*](videos.md).
- **Aviso de poco espacio** (desde el 03-12-2026; por equipo desde el 09-12-2026): `VideoStorageAlerts` deja en la
  campanita del club un aviso `VideoStorageLow` por equipo (enlace a `/club/espacio?equipo={teamId}`) cuando sus vídeos
  pasan del 80 % («Queda poco espacio de vídeo en {equipo}») y del 95 % («casi lleno») de su espacio, con lo que ocupan, el
  total y lo libre; uno solo abierto por equipo (clave `video-storage:{teamId}:{nivel}:{GB}`), que se resuelve al bajar de
  ese nivel (vídeos borrados) o al cambiar su espacio (otra clave), y el mismo no vuelve en una semana. Un vídeo que no
  cabe (`ClubVideoSpaceGuard`) avisa también, una vez al día y por espacio (`video-storage:{teamId}:full:{GB}:{día}`).
  Los avisos de un equipo que deja el club y los de antes, del club entero, se resuelven solos. Se revisa al empezar una
  subida, al subir, al borrar un vídeo, al cambiar las ampliaciones o los equipos y cada 6 horas (trabajo
  `license-alerts`).
- Pasarela: `Licensing:Provider`. Con `mock` (`MockPaymentGateway`: Development, FakeDatos y Pilot) se hace de Stripe
  sin cobrar: las sesiones de pago (`MockCheckoutSessions`) se completan en la página de
  pago con las tarjetas de prueba de Stripe, la pasarela deja en la cola los mismos avisos que mandaría Stripe y el
  trabajo `license-renewals` cobra (sin cobro real) las renovaciones. Con `stripe` (`StripeLicensePaymentGateway`) se
  paga en Stripe Checkout y los avisos llegan por `POST /api/licensing/stripe/webhook`. Los pagos quedan en
  `LicensePayments`. Production usa `stripe` (desde el 05-12-2026) y la API no arranca (`LicensingOptionsValidator`,
  con `LicensingOptions.Problem`) si falta la clave secreta (`sk_live_`/`rk_live_`: en Production nunca la de pruebas)
  o el secreto del webhook (`whsec_`), ni con `mock`: con la simulada cualquiera contrataría sin pagar. En el resto de
  entornos solo comprueba que el proveedor esté bien escrito (`Stripe` con mayúscula ya no cae en la simulada) y, con
  `stripe`, las claves y las URL de vuelta.
- Los avisos de la pasarela van a una cola (`PaymentEvents`) y `PaymentEventWorker` los aplica en orden de llegada;
  si uno falla se reintenta a 1, 5 y 15 minutos, 1 y 6 horas y después queda fallido, para reintentarlo desde `/jobs`.
  Al quedar fallido, y ante un cobro rechazado (con quién, el motivo y si la pasarela lo volverá a intentar), se avisa
  por correo al administrador (`Alerts:Email`; ver *Avisos al administrador* en [*Trabajos*](trabajos.md)).

## Pases

- `MatchPass` abre a una cuenta lo interno que una plantilla tiene de un partido ya jugado: el acta interna entera
  con los datos del equipo pero sin las notas del cuerpo técnico, los vídeos o las dos cosas y, si se permite, la
  descarga. Lo genera el club o el primer entrenador vigente (el resto del cuerpo técnico ve los pases del partido,
  con `canGive` a false, pero no los da ni los revoca): un código de 12 caracteres (enlace `{frontal}/pase/{código}`)
  de un solo canje que caduca si no se canjea en `Passes:RedeemDays` días (30); canjeado, queda ligado a esa cuenta
  para siempre. Solo se revoca mientras nadie lo ha canjeado: uno canjeado, de pago o gratis, ya no
  (`pass.redeemed_cannot_revoke`, 422; migración `RedeemedPassNotRevocable`), y los de antes de esa regla que se
  revocaron después de canjearse siguen revocados.
- **Solicitudes** (`MatchPassRequest`): sobre una plantilla pública, una cuenta de fuera pide el acceso a un partido
  jugado; al club le llega un aviso y, si la aprueba, se genera el pase que solo puede canjear quien lo pidió. Una
  plantilla privada no acepta solicitudes (`pass_request.squad_private`).
- **Mandar a una cuenta**: al generar el pase, `sendTo` (`kind` = `Club`, `Coach` o `Player` y el `id` de su perfil, no
  el de su cuenta de acceso) lo liga a esa cuenta (`ForUserId`, con el nombre en `ForUserName`): solo ella puede
  canjearlo (`pass.not_for_you`), le espera en «Por canjear» y le llega un aviso a la campanita (`PassReceived`, que se
  resuelve al canjearlo o al revocarlo). `GET /api/squads/{id}/pass-recipients?q=` dice a quién, sin enseñar a nadie
  nada que hoy no vea: los clubes y los técnicos con perfil (los que encuentra cualquiera en el buscador), los jugadores
  con cuenta de las plantillas que lleva quien lo manda (sin los que causaron baja) y quien ya trató con él (pidió
  acceso al club, o canjeó o recibió uno de sus pases); nunca la propia cuenta ni quien ya ve lo interno de esa
  plantilla. Al generar se comprueba con la misma lista (409 `pass.recipient_inside` o `pass.recipient_not_allowed`).
  Migración `PassSentToAccount` (rellena el nombre de los pases de solicitudes que ya había).
- **Mis pases**: `GET /api/passes/mine` da los canjeados (`passes`), los que la cuenta tiene por canjear (`toRedeem`:
  los pases de sus solicitudes aprobadas y los que le han mandado, sin canjear, primero los que aún valen; los caducados
  y revocados, para saber qué pasó; `fromRequest` y `sentByCoach` dicen de dónde viene) y sus solicitudes.
  `GET /api/passes/given` da los pases que ha dado quien pregunta (hasta 500, del más reciente): el técnico, los que
  generó él (`CreatedByCoachId`); el club, todos los de sus equipos, con quién dio cada uno y, si va ligado a una
  cuenta, cuál (`forAccount`); `canRevoke` solo si nadie lo ha canjeado y aún puede dar pases de esa plantilla, y `canGive` si ahora puede dar pases. `GET /api/passes/giveable` da
  las plantillas de las que puede dar pases (el club, las de sus equipos; el técnico, aquellas de las que hoy es el primer entrenador) con sus
  partidos ya jugados y si tienen acta interna y vídeo. Generar sigue siendo `POST /api/squads/{id}/matches/{matchId}/passes`,
  con las mismas comprobaciones que desde el acta interna.
- **Precios** (`MatchPassPrice`): el club fija uno por defecto para el acta y otro para el vídeo y, si quiere, uno
  propio por partido. Solo cobra pases el club con la cuenta de cobro activa (`PassSelling`): sin ella, sus pases solo
  pueden ser gratis (409 `pass.price_needs_payout_account` y parecidos).
- **Venta** (`PassSale`): un pase con precio se cobra al canjearlo con `IPaymentGateway`, que de momento es
  `FakePaymentGateway` (simulado, sin cobro real), y se guarda el reparto: `Passes:ClubSharePercent` (60) para el
  club y el resto para la plataforma; el porcentaje queda en cada venta y cambiarlo no reescribe el pasado.
- **Sin pagos simulados en publicación** (`Passes:SimulatedPayments`, false solo en Production hasta conectar Stripe
  Connect): con la pasarela simulada no se abre ninguna cuenta de cobro (409 `payout.unavailable`), así que ningún club
  puede poner precio y sus pases solo son gratis; si quedara alguna cuenta activa de antes, `FakePaymentGateway`
  rechaza el cobro y `SimulatedPayoutProvider` el envío (el importe vuelve al saldo). Con una pasarela de verdad
  (`IClubPayoutProvider.Simulated` = false) el ajuste no cuenta.

## Saldo y cobros del club

- `ClubPayoutAccount`: la cuenta de cobro del club en la pasarela. El CIF, la cuenta bancaria y la verificación los
  guarda la pasarela; la app, solo su referencia, su estado y los últimos dígitos.
- `PassTransaction`: el libro de movimientos del dinero de los pases (cada venta, cada cobro y cada cobro devuelto).
  Solo se añaden filas, con los nombres de entonces; el saldo de un club es la suma de su columna `ClubCents`. A los 6
  años, el trabajo `data-retention` borra el saldo entero de un club cerrado y cambia por «Cuenta borrada» el nombre de
  quien compró si su cuenta ya no existe (ver [*Datos personales*](datos-personales.md#plazos-de-conservación)).
- `ClubPayout`: «Cobrar» manda todo el saldo a la cuenta bancaria del club, desde `Passes:MinPayoutCents` (20 €). Se
  apunta antes de pedírselo a la pasarela y, si la pasarela lo rechaza o el banco lo devuelve, el importe vuelve al
  saldo. El trabajo `pass-payouts` (cada 5 minutos) da por recibidos los que ya han llegado, devuelve los rechazados,
  reintenta los que se quedaron sin pedir y manda solo el saldo que lleva `Passes:AutoPayoutDays` días (80) sin cobrar.
- La pasarela de cobros es `SimulatedPayoutProvider`: hace de Stripe Connect sin mover dinero (el alta de la cuenta
  sale bien al momento con una cuenta bancaria de prueba y cada cobro «llega» a los `Passes:SimulatedPayoutMinutes`).

## Taquilla

Solo de los partidos **en casa** de los equipos del club (fuera no se cobra entrada: 409 `attendance.away_match`), solo
de la cuenta de club y con su licencia vigente (403 `attendance.license_required`; lo apuntado se conserva).

- **Por equipos**: la taquilla es de los equipos que cubre la licencia del club (`Club.Teams`, en el orden en que se
  añadieron: el primer equipo y luego los filiales; `ClubAttendance.TeamIdsOf`, el sitio donde mirar si un día la
  licencia cobra por equipo). `GET /api/clubs/me/attendance` devuelve siempre todos en `teams` (`ClubAttendanceTeamDto`:
  nombre, nombre corto, escudo y su liga de la temporada, `competitionName`, o null si no juega ninguna; sus partidos
  propios se llevan igual), también con `teamId`, que solo acota `matches`; un equipo que no es del club, 403
  `club.team_not_linked`. Las ligas se leen de una vez para todos (`ICompetitionStore.GetByTeamsAsync`).

- **Modelo**: `MatchAttendance` (`MatchAttendances`) con `FreeEntries` (personas sin entrada), `OpenedAt`, `ClosedAt`,
  `CorrectedAt`, `DoorToken` y notas; sus tipos de entrada en `MatchTicketSales` (nombre, precio y `Sold`, lo apuntado a
  mano), y cada toque de la puerta en `MatchAttendanceEntries` (`Id` que pone el móvil, `TicketId` o nada si es sin
  entrada, `DeviceId`, `MadeAt` del móvil, `RecordedAt` y `UndoneAt` si se deshizo). Las cifras son lo de a mano más los
  toques sin deshacer; un partido está apuntado si se abrió en directo o se apuntó a mano (`CorrectedAt`).
- **En directo**: se abre el día del partido (hora de España) y nunca uno aplazado o cancelado (409
  `attendance.not_match_day`); la cuenta del club la abre con sus tipos de entrada (`/open`, o los cambia con
  `/tickets`; uno con toques no se quita: 422 `attendance.ticket_in_use`) y la vuelve a abrir si se cerró. Cada toque
  (`/entries`, hasta 500 por lote, en orden) es `Enter` (una persona) o `Undo` (el toque con ese id): un id que ya está
  no cuenta otra vez, así que los reintentos y la cola de un móvil sin cobertura no duplican nada; lo que no se puede
  guardar vuelve en `rejected` con su código y el resto se guarda. Con la taquilla cerrada todavía entra un toque hecho
  antes del cierre (o hasta 2 minutos después) si nadie la ha corregido a mano desde entonces; la hora de un móvil
  adelantado se recorta a la del servidor. La huella (`/stamp`) cambia con cada toque, «Deshacer» o cambio de la taquilla.
- **Enlace de la puerta**: `POST …/door-link` saca un código de 24 caracteres (único; uno nuevo deja sin valor el
  anterior) y `DELETE` lo quita. Con `/api/box-office/{token}`, sin cuenta, solo se ve y se lleva esa taquilla: abrirla
  si nadie la ha abierto, apuntar y cerrarla; vale hasta el final del día siguiente al del partido (404 después). Cambiar
  los tipos, volver a abrirla, corregirla y el enlace son solo de la cuenta del club.
- **A mano** (`PUT /api/clubs/me/attendance/matches/{matchId}`): desde el día del partido y con la taquilla cerrada
  (409 `attendance.box_office_open`). Guarda las cifras como vienen (con los toques ya dentro: se suman a `Sold` y
  `FreeEntries` y se borran) y, con `stamp`, comprueba que no ha entrado nada entretanto (409 `attendance.changed`).
- **Exportar** (`GET /api/clubs/me/attendance/export`): solo los partidos en casa con taquilla apuntada. Sin `matchId`,
  toda la temporada (o la del equipo `teamId`); con `matchId` repetido (hasta 200), solo esos. Dos formatos (`format`;
  sin él, CSV como siempre; otro valor, 400):
  - `csv`: para Excel en español (punto y coma, coma decimal, UTF-8 con BOM), una fila por tipo de entrada, con las
    personas sin entrada, y una de totales.
  - `xlsx`: un libro de Excel con tres hojas. «Resumen» (las cifras de lo exportado: partidos, personas, entradas,
    recaudación y medias; por equipo si son varios, y por tipo de entrada), «Partidos» (uno por línea, con fecha, equipo
    si son varios, resultado y cifras; filtro y cabecera fija) y «Entradas» (cada tipo de entrada de cada partido). Las
    cifras van como números, euros y fechas de verdad, y los totales como `SUBTOTAL` (siguen al filtro).
  El nombre lo pone la API: «Taquilla Local - Visitante dd-mm-aaaa» con uno (uno propio sin rival, por su nombre),
  «Taquilla del club 2026-2027 (3 partidos)» con varios y «Taquilla del club 2026-2027» con toda la temporada (con
  `teamId`, el nombre del equipo en vez de «del club»).
- **Hojas de cálculo** (`Application/Common/Spreadsheets`): `Sheet`/`SheetTable` describen lo que va en cada hoja
  (columnas con su tipo: texto, entero, euros o fecha), y `XlsxWriter` (Office Open XML escrito a mano con
  `System.IO.Compression` y `XmlWriter`, sin paquetes de terceros) y `CsvWriter` lo escriben. Sirven para cualquier otra
  exportación.
- La migración `AttendanceBoxOffice` pasó las filas de antes a «sin entrada» = asistentes − vendidas y las dejó como
  apuntadas.
- **Partidos propios** (desde el 03-12-2026, migración `OwnMatches`): los que no trae la liga (un amistoso, uno de copa,
  un torneo...) se añaden desde la taquilla en `OwnMatches` (`OwnMatch`: equipo del club, `Kind` = `Friendly`, `Cup`,
  `Tournament` u `Other`, rival y nombre escritos a mano, al menos uno de los dos —422 `own_match.name_required`—, fecha
  entre hace un año y dentro de un año —422 `own_match.date_out_of_range`— y campo si no es el de siempre). Son datos del
  entorno, nunca de la base real (la copia de los reales borraría un partido que no está allí), y no cuentan en la
  clasificación, las estadísticas, las sanciones ni las convocatorias. Su taquilla es la misma `MatchAttendance`, con
  `OwnMatchId` en vez de `MatchId` (siempre uno de los dos: `CK_MatchAttendances_OneMatch`), así que el directo, el enlace
  de la puerta, lo apuntado a mano y el CSV (columna «Jornada o tipo»: «Torneo · Torneo de Navidad») van igual.
  `HomeFixtures` busca el partido en los dos sitios; en las respuestas, `match` lleva el rival (o el nombre) como
  visitante, sin jornada, y `own` sus datos. Se listan los de la temporada que se está viendo y, si es la que está en
  curso, también los de después (la pretemporada). Cambiar el equipo se lleva la taquilla; con ella abierta no se cambia
  ni se borra (409 `own_match.box_office_open`), y borrarlo borra antes su taquilla (la FK no va en cascada: el club ya
  borra en cascada las dos tablas).

## Agenda del club

`GetClubAgendaHandler` junta la agenda de la plantilla de cada equipo del club en la temporada que se está viendo (la
misma consulta que `GET /api/squads/{id}/agenda`, una vez por plantilla, así el club ve lo mismo que el cuerpo técnico
de cada una) y marca cada evento con su equipo y su plantilla. Un partido entre dos equipos del club sale una vez por equipo.
Los equipos sin plantilla abierta salen en `teams` con `squadId` nulo. Solo la cuenta de club y con su licencia vigente
(403 `club_agenda.license_required`). No incluye la Agenda propia de cada entrenador (sus herramientas personales).
