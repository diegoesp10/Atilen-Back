# Datos personales y registro de actividad

Lo que la plataforma hace con los datos personales por su cuenta, aparte de cada función: la descarga de los datos de
cada cuenta, el registro de actividad, que deja constancia de las acciones delicadas, y los plazos de conservación, que
borran lo que ya no hace falta guardar. Lo que se le cuenta al usuario está en la política de privacidad del frontal
(`views/legal/PrivacyView.vue`: los derechos en el apartado 10 y el registro en el 11).

## Descargar mis datos

`GET /api/auth/data` (`ExportMyDataCommand`, en `Application/Privacy/Export`) da a cada cuenta una copia de lo que Atilen
guarda de ella (derechos de acceso y portabilidad, artículos 15 y 20 del RGPD). Es un comando y no una consulta porque
anota la descarga en el registro de actividad. La cuenta sale del token: no hay forma de pedir la de otro.

- **Qué se lee** (`Infrastructure/Privacy/PersonalDataReports*.cs`): la cuenta; el perfil (jugador, técnico o club); sus
  plantillas (la ficha del jugador, o el puesto del técnico) con lo que el club anotó de él; sus lesiones, titulaciones,
  nombramientos y equipos del club; la licencia y sus pagos; los pases dados, canjeados, pedidos y comprados, y los
  cobros del club; seguimientos, ejercicios, sesiones planificadas, jugadas destacadas y la lista de sus vídeos; avisos,
  sesiones abiertas, dispositivos de las notificaciones, consentimientos de cookies y lo que hizo según el registro de
  actividad. Cada sección se lee sin seguimiento y apunta los identificadores que necesita; los nombres (equipos,
  clubes, temporadas, partidos, fichas) se resuelven después de una vez (`PersonalDataLabels`), sin una consulta por
  fila.
- **Qué no sale**: contraseñas y sus huellas, la `SecurityStamp`, los tokens de las sesiones (de cada una, solo cuándo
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

## Registro de actividad

Una tabla, `AuditEntries` (`Domain/Audit/AuditEntry.cs`), con una fila por acción delicada: cuándo, qué (`AuditAction`,
guardada como texto), quién (tipo de autor, su usuario y su nombre tal y como era entonces), en qué club, un resumen en
español y, para quien investiga, un detalle técnico (identificadores, o el método y la ruta en lo del administrador). No
se guarda el cuerpo de ninguna petición: ni contraseñas ni lo que se escribe en los formularios.

| Grupo | Acciones |
|---|---|
| Administración | Cada escritura de `/api/admin/*` que sale bien (en la API y en el servicio de vídeo); sus accesos, también los fallidos y los del segundo paso |
| Cuentas | Cambio de contraseña desde la cuenta y con el enlace del correo; descarga de sus datos |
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

El trabajo `data-retention` («Plazos de conservación», una vez al día; ver [*Trabajos*](trabajos.md)) lanza
`ApplyDataRetentionCommand` (`Application/Privacy/Retention/ApplyDataRetention.cs`): borra con un solo `DELETE` las filas
del registro cuyo `RetainUntil` ya pasó y deja en el historial de /jobs cuántas.

## Pruebas

- `tests/Atilen.Application.Tests/Privacy/ExportMyDataTests.cs`: el contenido del ZIP (datos, ficheros y LEEME), el
  fichero que ya no está, que las claves del almacén no llegan al JSON, el administrador, el límite y los nombres de los
  ficheros dentro del ZIP.
- `tests/Atilen.Api.Tests/Isolation/TenantIsolationTests.cs`, `Each_account_downloads_only_its_own_data` (SQL Server
  local): cada cuenta de los dos clubes descarga su correo, su perfil y los nombres de su club, sin rastro de las del
  otro; sin sesión, 401.
- `tests/Atilen.Application.Tests/Audit/AuditLogTests.cs`: los plazos, el recorte de los textos, quién sale como autor,
  que solo el administrador deja cambios de administración, los días en hora de España y la purga.
- `tests/Atilen.Application.Tests/Audit/AuditReportsSqlTests.cs` (SQL Server local): filtros, búsqueda literal y purga.
- `tests/Atilen.Api.Tests/Audit/AdminAuditTests.cs` (la API entera sobre SQL Server): el acceso del administrador, el
  fallido y una escritura que sale bien quedan anotados; la que acaba en 409 y las lecturas, no.
- Las pruebas de cada caso de uso que anota usan `Support/RecordedAudit.cs` y comprueban lo anotado donde importa (pases,
  contraseña nueva, accesos del administrador). `GET /api/admin/audit` entra en la batería de aislamiento como el resto
  de `/api/admin/*`.
