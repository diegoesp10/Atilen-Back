# Datos personales y registro de actividad

Lo que la plataforma hace con los datos personales por su cuenta, aparte de cada función: la descarga de los datos de
cada cuenta, la baja, el registro de actividad, que deja constancia de las acciones delicadas, y los plazos de
conservación, que borran lo que ya no hace falta guardar. Lo que se le cuenta al usuario está en la política de privacidad del frontal
(`views/legal/PrivacyView.vue`: los derechos y la baja en el apartado 10, y los plazos y el registro en el 11).

## Descargar mis datos

`GET /api/auth/data` (`ExportMyDataCommand`, en `Application/Privacy/Export`) da a cada cuenta una copia de lo que Atilen
guarda de ella (derechos de acceso y portabilidad, artículos 15 y 20 del RGPD). Es un comando y no una consulta porque
anota la descarga en el registro de actividad. La cuenta sale del token: no hay forma de pedir la de otro.

- **Qué se lee** (`Infrastructure/Privacy/PersonalDataReports*.cs`): la cuenta; el perfil (jugador, técnico o club); sus
  plantillas (la ficha del jugador, o el puesto del técnico) con lo que el club anotó de él; sus lesiones, titulaciones,
  nombramientos y equipos del club; la licencia y sus pagos; los pases dados, canjeados, pedidos y comprados, y los
  cobros del club; seguimientos, ejercicios, sesiones planificadas, jugadas destacadas y la lista de sus vídeos; avisos,
  sesiones abiertas, dispositivos de las notificaciones y para entrar con huella o cara (su nombre, cuándo se dieron de
  alta y si están sincronizados), consentimientos de cookies y lo que hizo según el registro de
  actividad. Cada sección se lee sin seguimiento y apunta los identificadores que necesita; los nombres (equipos,
  clubes, temporadas, partidos, fichas) se resuelven después de una vez (`PersonalDataLabels`), sin una consulta por
  fila.
- **Qué no sale**: contraseñas y sus huellas, la `SecurityStamp`, la clave pública y el contador de las passkeys (nada
  biométrico: eso no llega nunca a Atilen), los tokens de las sesiones (de cada una, solo cuándo
  se abrió, se usó y se cerró), las claves de los almacenes y los datos de otras personas: de la plantilla sale su
  propio puesto, no los compañeros, y de un pase del club, solo el nombre de quien lo canjeó, como en la propia web.
  Los vídeos van como lista, sin el fichero: se ven y se descargan en Atilen.
- **El ZIP** (`PersonalDataArchive`): `datos.json` (JSON indentado, los enumerados como texto en inglés, las fechas en
  ISO 8601 UTC), los ficheros en `ficheros/` (la foto y los documentos de titulaciones y lesiones, con su nombre limpio
  y numerado; el campo `file` del JSON dice cuál es) y `LEEME.txt`, que explica cada parte y lista los ficheros que ya
  no estaban en el almacén. Se escribe en un fichero temporal que se borra al cerrarse, no en memoria, y se envía con
  `Cache-Control: no-store`.
- **Límite**: una descarga cada 5 minutos y 5 al día por cuenta (`DataExportLimiter`, sobre `PerAccountLimiter`, el
  mismo que los correos de la cuenta); si no, 409 `privacy.export_too_soon` con los minutos que faltan.

## Darme de baja

`POST /api/auth/deletion` (`RequestAccountDeletionCommand`, en `Application/Privacy/Deletion`) es el derecho de supresión
(artículo 17 del RGPD). Se confirma con la contraseña, que cuenta para el bloqueo por intentos como al entrar, y no borra
al momento: guarda una `AccountDeletion` (`Domain/Privacy`) que vence a los **30 días**, y desde ese momento la cuenta no
se puede usar.

- **Al pedirla**: se cancela la renovación de la licencia (sin devolución de lo pagado), se revoca el acceso (cambia la
  `SecurityStamp`, así que los tokens que quedan dejan de valer), se cierran todas sus sesiones
  (`SessionsClosedBy.DeletionRequested`) y la cookie de este navegador, se anota en el registro y llega un correo con la
  fecha. Mientras esté pendiente, el login (`LoginHandler`) responde 409 `privacy.deletion_pending` con la fecha y la
  renovación de la sesión (`AuthSessions`) no renueva ninguna.
- **Un club con dinero de los pases** no puede pedirla hasta cobrarlo: con un cobro de camino al banco, 409
  `privacy.deletion_payout_open`; con saldo (la suma de `ClubCents` de sus movimientos), 409 `privacy.deletion_balance`
  con el importe. El administrador no tiene cuenta que borrar: 403.
- **Cancelarla**: `POST /api/auth/deletion/cancel`, sin sesión, con el email y la contraseña como al entrar; la cuenta
  queda como estaba (salvo la renovación, que se reanuda a mano) y se abre la sesión. Se anota y llega un correo.
- **Cumplirla**: el trabajo `data-retention` lista las vencidas (`ListDueAccountDeletionsQuery`, 200 por vuelta, la más
  antigua primero) y cumple cada una en su propio ámbito (`CompleteAccountDeletionCommand`); un fallo queda en el
  historial del trabajo y no para las demás. Llega el último correo y el registro la anota a nombre de la plataforma.

| Cuenta | Se borra | Se queda |
|---|---|---|
| Jugador | Perfil (nombre, fecha de nacimiento, foto, perfil público, verificación), lesiones con sus documentos y propuestas, seguimientos, jugadas destacadas, avisos, vídeos vistos y sugerencias | Su ficha en cada plantilla, «De baja» y sin enlace a la cuenta (`Squad.ForgetPlayer`): es el historial del club, con el nombre que el club le puso |
| Técnico | Perfil, titulaciones con sus documentos, biblioteca y sesiones planificadas (los ejercicios se sueltan de los entrenamientos del club), seguimientos, jugadas destacadas, avisos y vídeos vistos | Sale del cuerpo técnico (`Squad.ForgetStaff`) y se revocan sus nombramientos; lo que anotó en las plantillas sigue en ellas a nombre de «Técnico dado de baja», también en las valoraciones de árbitros y en las jugadas que envió (`Highlight.SentByCoachId`) |
| Club | Avisos, vídeos vistos, verificación y redes | El club cerrado con su nombre (`Club.Close`) y las plantillas de sus equipos cerradas (`Squad.Close`): nadie las ve ni entra, y los equipos quedan libres. Si el club vuelve a darse de alta (el índice único del nombre solo mira los abiertos) o otro club añade el equipo, la plantilla se reabre (`ClosedSquadReopening`) |

En las tres se borran la cuenta de Identity (y con ella, en cascada, sus sesiones y sus dispositivos de las
notificaciones) y los pases que pidió, y el correo queda libre para otra cuenta; sus elecciones de cookies se quedan
hasta su plazo, sin enlace a la cuenta. Lo que la ley obliga a guardar (compras, pagos y movimientos del saldo) se queda,
bloqueado, hasta su plazo (ver abajo). Los borrados van en una transacción
(`Infrastructure/Privacy/PersonalDataEraser.cs`, un `DELETE` por tabla) y los ficheros (foto y documentos), después, sin
parar si alguno ya no está (`Common/StoredFiles.cs`). Lo que la cuenta hizo antes conserva su nombre en el registro de
actividad hasta que caduca.

Lo cerrado no se esconde con un filtro global (`HasQueryFilter`): cada almacén que busca plantillas, clubes o técnicos
para usarlos filtra `ClosedAt == null` o `DeletedAt == null` (`SquadStore`, `ClubStore`, el buscador, los destinatarios
de los pases, la lista de clubes del administrador), igual que con el aislamiento entre clubes.

## Registro de actividad

Una tabla, `AuditEntries` (`Domain/Audit/AuditEntry.cs`), con una fila por acción delicada: cuándo, qué (`AuditAction`,
guardada como texto), quién (tipo de autor, su usuario y su nombre tal y como era entonces), en qué club, un resumen en
español y, para quien investiga, un detalle técnico (identificadores, o el método y la ruta en lo del administrador). No
se guarda el cuerpo de ninguna petición: ni contraseñas ni lo que se escribe en los formularios.

| Grupo | Acciones |
|---|---|
| Administración | Cada escritura de `/api/admin/*` que sale bien (en la API y en el servicio de vídeo); sus accesos, también los fallidos y los del segundo paso |
| Cuentas | Cambio de contraseña desde la cuenta y con el enlace del correo; dispositivos para entrar con huella o cara añadidos y quitados; descarga de sus datos; baja pedida, cancelada y cumplida |
| Licencias | Inicio del pago, alta confirmada, cobros (primero, renovación, ampliaciones a mitad de periodo) y cobros rechazados, cambios de la renovación, cancelarla y reanudarla, técnicos y espacio de vídeo |
| Pases y cobros | Pase dado, retirado y canjeado; solicitudes aceptadas y rechazadas; precios del club y de un partido; cobro del saldo y alta de la cuenta de cobro |
| Club | Nombramiento de un técnico (alta, cambio de validez, fin y canje del código, también al registrarse con él) y equipos que el club añade o quita |

Cómo se anota:

- **Lo del administrador**, sin tocar cada endpoint: `Hosting/AdminAuditMiddleware.cs` mira, tras la respuesta, si fue
  una escritura (no `GET`, `HEAD` ni `OPTIONS`) de un endpoint con la política `Admin`, del administrador y con un 2xx;
  entonces manda `RecordAdminChangeCommand` con el `WithSummary` del endpoint como resumen y `MÉTODO ruta?consulta`
  como detalle. Lo que falla (un 409, un 400) no cambia nada y no se anota. Un endpoint de administración nuevo queda
  anotado sin hacer nada más.
- **Lo de las cuentas**, en cada caso de uso: `IAuditLog` (`Application/Audit/AuditLog.cs`) añade la fila al contexto
  antes de su `SaveChangesAsync`, así que se guarda en la misma transacción que el cambio: si el cambio falla, no queda
  rastro de algo que no pasó. `RecordAsync` toma como autor a quien llama (y, en una cuenta de club, su club);
  `RecordForAccountAsync` busca la cuenta por su usuario cuando no hay sesión (la contraseña nueva con el enlace del
  correo); `Record` lleva el autor explícito (la pasarela de pago, el técnico que canjea su código al registrarse).
- **Los accesos del administrador** (`Admin/AdminLoginCommand.cs`, `AdminSignInAudit`) se guardan aunque la petición
  acabe en error: la contraseña mala, el código del segundo paso incorrecto o caducado.

Se guarda **2 años**; lo de las bajas de cuenta, **5**, como lo que queda bloqueado de la cuenta para poder demostrar
que se hizo. Cada fila lleva su `RetainUntil` desde que se anota.

### El visor

`GET /api/admin/audit` (solo el administrador) devuelve una página (`page`, `pageSize` hasta 200) de lo más reciente
primero, con el total y las opciones de los filtros: días desde y hasta (enteros, en hora de España), acción, tipo de
autor, club y texto en el resumen, el autor o el detalle. La búsqueda se hace en SQL Server (`Infrastructure/Audit/
AuditStores.cs`; el texto va escapado: un `%` o un `_` se buscan tal cual) con índices por fecha, por club y fecha y por
acción y fecha. En el frontal es la pestaña «Registro de actividad» de /jobs (`components/admin/AuditLogPanel.vue`).
Mirar el registro es una lectura: no se anota.

## Plazos de conservación

Los plazos que se cumplen solos están en un solo sitio, `Domain/Privacy/RetentionPeriods.cs` (en días, con los
bisiestos: el registro de actividad, `AuditEntry.RetentionOf`, también los toma de ahí), y los aplica el trabajo
`data-retention` («Plazos de conservación», una vez al día; ver [*Trabajos*](trabajos.md)), en este orden:

1. **Bajas vencidas** (ver arriba), una a una.
2. **Plantillas de un club cerrado hace más de 1 año** (`ListExpiredClosedSquadsQuery` y `PurgeClosedSquadCommand`, una
   a una y en su propio ámbito): se borra la plantilla entera en una transacción (`Infrastructure/Privacy/
   ClosedSquadEraser.cs`): fichas, cuerpo técnico, lesiones con sus documentos, propuestas de las crónicas, notas,
   estadísticas, entrenamientos con su asistencia, convocatorias, jugadores a prueba, ejercicios, vídeos con su análisis
   y sus visionados, y los pases con sus precios y solicitudes. Antes suelta lo que llega desde fuera sin cascada: una
   recaída o una continuación anotada en otra temporada se queda como una lesión más, y la copia de un ejercicio en una
   sesión de otro, entera y sin enlace. No toca las compras ni los cobros (no cuelgan de la plantilla) ni las jugadas
   destacadas, que son de quien las guardó. Si el club ha vuelto a por la plantilla mientras tanto, no borra nada.
   - **Los archivos de los vídeos** solo los puede borrar el servicio de vídeo, el único con la llave del almacén: su
     `ClosedSquadVideosWorker` (al arrancar y cada 6 horas) lanza `DeleteClosedSquadVideosCommand`, que elimina los
     vídeos de esas plantillas como si los eliminara su club (la fila queda marcada, el compresor suelta el suyo y el
     archivo se borra) y descarta las subidas a medias. Hasta entonces la API no lista la plantilla ni la borra.
3. **Lo demás, de golpe** (`ApplyDataRetentionCommand`, un `DELETE` o un `UPDATE` por tabla;
   `Infrastructure/Privacy/ExpiredDataEraser.cs`):
   - de un club cerrado hace más de 1 año, su taquilla (con las entradas apuntadas en directo y sus móviles), los
     partidos que añadió y los nombramientos que ya no usa ningún cuerpo técnico;
   - el registro de actividad cuyo `RetainUntil` ya pasó (2 años; lo de las bajas, 5);
   - lo que acredita cada baja (`AccountDeletion`), a los 5 años de cumplirse o cancelarse;
   - las elecciones de cookies, a los 2 años (cada una vale un año y se guarda otro para poder demostrarla);
   - compras, licencias, cobros y movimientos del saldo, a los 6 años: de un club cerrado, todo su saldo (ventas,
     movimientos, cobros y cuenta de cobro) y su licencia, contados desde el cierre (desde entonces no se mueve nada); la
     licencia de un técnico o un jugador borrado, contados desde la baja; y lo que compró una cuenta borrada en un club
     que sigue, contado desde cada compra: la venta se borra y el movimiento del saldo y el pase se quedan con «Cuenta
     borrada» en vez del nombre (`AccountDeletion.ErasedAccountName`), porque el saldo es la suma de los movimientos y el
     pase sigue contando como canjeado;
   - las solicitudes de piloto (nombre, cargo, correo y teléfono de quien escribe), al año de su último cambio de estado
     o, si nadie la ha tocado, de llegar.

El club cerrado se queda (su nombre no es un dato personal y lo necesitan sus compras y cobros hasta su plazo). El
historial de /jobs dice cuántas cosas de cada tipo se han borrado (`DataRetentionSummary`), y un fallo en una baja o en
una plantilla queda en él sin parar las demás.

## Pruebas

- `tests/Atilen.Application.Tests/Privacy/ExportMyDataTests.cs`: el contenido del ZIP (datos, ficheros y LEEME), el
  fichero que ya no está, que las claves del almacén no llegan al JSON, el administrador, el límite y los nombres de los
  ficheros dentro del ZIP.
- `tests/Atilen.Api.Tests/Isolation/TenantIsolationTests.cs`, `Each_account_downloads_only_its_own_data` (SQL Server
  local): cada cuenta de los dos clubes descarga su correo, su perfil y los nombres de su club, sin rastro de las del
  otro; sin sesión, 401.
- `tests/Atilen.Domain.Tests/AccountDeletionTests.cs`: el plazo, cancelar y cumplir, el olvido del jugador y del técnico
  (perfil y plantillas) y el cierre y la reapertura de la plantilla y del club.
- `tests/Atilen.Api.Tests/Privacy/AccountDeletionTests.cs` (la API entera sobre SQL Server, con un club sembrado por
  prueba): la contraseña mala, el token que deja de valer, el login que responde 409 y la cancelación; la baja cumplida
  de un jugador (ficha «De baja», lesiones y seguimiento borrados, correo libre), de un técnico y de un club, que vuelve
  con otra cuenta y recupera su plantilla; y el club con un cobro de camino o con saldo.
- `tests/Atilen.Api.Tests/Privacy/AccountDeletionTests.cs`, `A_squad_closed_for_a_year_is_purged_by_the_daily_job`: la
  plantilla de un club cerrado hace un año se borra por los casos de uso de la API, y la pasada de golpe corre entera.
- `tests/Atilen.Application.Tests/Privacy/DataRetentionTests.cs`: el plazo de cada cosa y los documentos de la plantilla
  borrada, aunque el almacén falle con uno.
- `tests/Atilen.Application.Tests/Privacy/DataRetentionSqlTests.cs` (SQL Server local): una plantilla llena de un club
  cerrado hace 400 días espera a que el servicio de vídeo quite sus vídeos y se va entera, sin tocar la del club cerrado
  hace 10 días ni la recaída de otra temporada; después, su taquilla, sus partidos y sus nombramientos. Las compras y los
  cobros de clubes cerrados y cuentas borradas a los 6 años, y lo que acredita una baja y las cookies a su plazo.
- `tests/Atilen.Application.Tests/Audit/AuditLogTests.cs`: los plazos, el recorte de los textos, quién sale como autor,
  que solo el administrador deja cambios de administración y los días en hora de España.
- `tests/Atilen.Application.Tests/Audit/AuditReportsSqlTests.cs` (SQL Server local): filtros, búsqueda literal y purga.
- `tests/Atilen.Api.Tests/Audit/AdminAuditTests.cs` (la API entera sobre SQL Server): el acceso del administrador, el
  fallido y una escritura que sale bien quedan anotados; la que acaba en 409 y las lecturas, no.
- Las pruebas de cada caso de uso que anota usan `Support/RecordedAudit.cs` y comprueban lo anotado donde importa (pases,
  contraseña nueva, accesos del administrador). `GET /api/admin/audit` entra en la batería de aislamiento como el resto
  de `/api/admin/*`.
