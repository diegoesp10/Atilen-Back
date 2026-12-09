# Notificaciones push

Los avisos de la campanita (`Alerts`) salen también como notificaciones Web Push (RFC 8030, cifradas según el RFC 8291 y
firmadas con VAPID, RFC 8292) en los navegadores donde la cuenta las ha activado. No cambia quién crea los avisos:
cualquier `Alert` nuevo sale también por aquí (convocatoria enviada o cambiada, no convocado, recordatorio del día antes,
entrenamientos, faltas, sanciones, pases, licencia...).

- **Suscripciones** (`PushDevices`, `Domain/Push`): la dirección del servicio push (`endpoint`, única y con
  intercalación binaria: un navegador recibe las de una sola cuenta, la última que las activa), las claves del navegador
  (`p256dh`, `auth`), un nombre («Chrome en Android») y la última entrega. Solo se admiten direcciones de
  `WebPush:AllowedHosts` (Google, Mozilla, Apple y Microsoft). Se borra la que el servicio da por muerta (404 o 410),
  salvo en sus dos primeros minutos (`PushDevice.IsNew`: la primera suscripción de un navegador tarda unos segundos en
  existir para su servicio, y mientras tanto cuenta como fallo pasajero), y la que falla 5 veces seguidas
  (`PushDevice.MaxFailures`). Quitarla (`/unsubscribe`, también al salir de la cuenta) y cambiarla (`/renew`, desde el
  service worker) van sin sesión, con su secreto `auth` como prueba. Lo que cada cuenta silencia está en
  `PushSettings`, y los tipos que puede elegir cada tipo de cuenta, con su texto, en `PushKinds`.
- **Envío** (`DispatchPushesCommand` y `PushDispatchWorker`, solo en la API): cada aviso sale una vez aunque haya varios
  procesos (`Alerts.PushedAt`, que el primero marca con un `UPDATE` atómico). Lo despierta un `SaveChangesInterceptor`
  en cuanto se guardan avisos nuevos y, si no, repasa cada 30 s, de 50 en 50. No sale lo ya visto o resuelto en la app,
  lo silenciado ni lo de más de `WebPush:MaxAgeHours` (12: con el proceso parado, al volver no llega todo de golpe). Un
  fallo pasajero (429, 5xx o sin respuesta) se repite al cabo de 1 s y de 5 s, también en la notificación de prueba; el
  servicio push guarda la notificación `WebPush:TimeToLiveHours` (24) si el dispositivo está apagado o sin red.
- **Contenido** (`PushContent`): título, texto y enlace del aviso, y una etiqueta (`tag`) con su clave sin la marca de
  tiempo, para que en el dispositivo una convocatoria cambiada sustituya a la anterior. Como se ve en la pantalla de
  bloqueo, la posible lesión (`InjuryProposal`) va sin el nombre del jugador y la falta a un entrenamiento
  (`TrainingAbsence`), sin el motivo.
- **Claves VAPID** (`WebPush:PublicKey` y `WebPush:PrivateKey`, P-256 en base64url) y `WebPush:Subject`, el contacto
  del servidor dentro de la firma (`mailto:` o `https:`; Safari no las acepta sin él). Nunca en el repositorio:
  `Start-Docker.ps1` genera un par la primera vez en el `.env` de desarrollo, piloto y datos falsos
  (`TT_VAPID_PUBLIC_KEY`, `TT_VAPID_PRIVATE_KEY`); en publicación van en `.env.production` (`.\scripts\New-VapidKeys.ps1`
  las enseña para copiarlas) y, para `dotnet run`, `.\scripts\New-VapidKeys.ps1 -UserSecrets` las guarda en los
  user-secrets sin enseñarlas. En Docker el contacto es `TT_PUBLIC_URL`; si no es `https:` (en local, `http://`), se
  avisa en el log y se manda sin contacto. Sin claves la API arranca igual: `GET /api/push/config` dice que no hay
  notificaciones y lo pendiente se da por enviado. Cambiar las claves deja sin valor las suscripciones: la web vuelve a
  suscribir a quien las tenga activadas la próxima vez que entre.
- Librería `Lib.Net.Http.WebPush` (licencia MIT). La migración `PushNotifications` crea `PushDevices` y `PushSettings`,
  añade `Alerts.PushedAt` (los avisos de antes quedan como enviados) y mete en `CookieDefinitions` el service worker y
  la suscripción.
