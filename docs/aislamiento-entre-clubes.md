# Aislamiento entre clubes

Cada club, cada técnico y cada jugador solo llega a lo suyo. El acceso se comprueba en cada caso de uso (`SquadAccess`,
`TrainingAccess`, `VideoAnalysisReader.ScopeAsync`…), no con un filtro automático en todas las consultas: se decidió así
el 10-12-2026 (ver [*Decisiones*](decisiones.md)). Para que un endpoint que se olvida de comprobarlo no pase
desapercibido, `tests/Atilen.Api.Tests` arranca la API de verdad sobre unas bases solo suyas y prueba **todos** los
endpoints con cuentas de otro club.

## Qué se prueba

`TenantIsolationTests` tiene cuatro pruebas:

- **`Every_endpoint_is_admin_only_open_or_probed`**: recorre los endpoints que atiende la API (`EndpointDataSource`) y
  falla si alguno no está en uno de estos tres sitios:
  - es de administración (su política es `AuthClaims.AdminPolicy`);
  - está en `Isolation/OpenEndpoints.cs`, con el porqué: *Público* (la liga, los catálogos, los perfiles públicos),
    *Propio* (lo de quien llama, sacado del token, sin identificadores de nada ajeno) o *Credencial* (el código de la
    ruta es la llave: invitaciones, pases, la taquilla de la puerta);
  - tiene su prueba en `Isolation/Probes`.

  También falla si una entrada se queda obsoleta (el endpoint ya no existe), si un endpoint está a la vez en las pruebas
  y en el catálogo, o si no tiene nombre (`WithName`). **Un endpoint nuevo sin su prueba rompe la CI.**
- **`Admin_endpoints_refuse_every_other_account`**: cada endpoint de administración responde 401 sin sesión y 403 al
  club, al técnico y al jugador de B.
- **`No_account_of_another_club_reaches_what_is_not_its_own`**: pasa todas las pruebas de `Isolation/Probes`.
- **`Each_account_downloads_only_its_own_data`**: «Descargar mis datos» (`GET /api/auth/data`) es *Propio*, pero lleva
  todo lo de la cuenta, así que se abre el ZIP: el club, el técnico y el jugador de B, y el jugador de A, reciben su
  correo, su perfil y el nombre de su club, y ningún correo de las cuentas del otro club; sin sesión, 401.
- «Darme de baja» (`POST /api/auth/deletion`) es *Propio* y cancelarla (`POST /api/auth/deletion/cancel`) es *Público*,
  con el email y la contraseña como el login; los dos se prueban de punta a punta en `Privacy/AccountDeletionTests.cs`
  con un club propio, porque una baja dejaría sin cuenta al mundo compartido de esta batería.
- Los dispositivos para entrar con huella o cara (`/api/auth/passkeys`) son *Propio*: el de la ruta se busca solo entre
  los de la cuenta y el reto del alta es de quien lo pidió. Lo prueba `Auth/PasskeyTests.cs` con un dispositivo hecho a
  mano (`Support/SoftwareAuthenticator.cs`): otra cuenta no lo ve, no le cambia el nombre ni lo quita, y no puede usar
  el reto de otra.

## El mundo de la prueba

`WorldSeeder` siembra en la base, con las fábricas del dominio, dos clubes iguales (A y B: club, equipo, filial sin
plantilla, técnico, un jugador con cuenta y otra ficha sin ella, partido jugado con su vídeo y su árbitro, partido por
jugar, una ficha federativa y una propuesta de lesión), un club C que solo es el rival de B en el partido de los cambios
de horario, y un técnico sin club para la licencia individual. Después entra por la API con cada cuenta. Los clubes
tienen nombres propios (CD Alameda, CD Bosque, CD Castañar): el catálogo de clubes lee una letra suelta como filial.

Las bases (`Atilen_Api_*`) y la carpeta de ficheros (`%TEMP%\atilen-api-tests`) se borran al acabar. El host quita
los trabajos en segundo plano y el límite de llamadas, apaga las descargas de las webs, las copias de seguridad y el análisis de vídeo, usa la
licencia simulada, deja los correos en una carpeta y genera unas claves VAPID nuevas en cada ejecución.

## Cómo es una prueba

Cada `Probe` dice el endpoint, su dueño (casi siempre una cuenta de B) y la petición. El recorrido:

1. Cada cuenta entra una vez (la primera consulta crea la licencia de prueba).
2. Los dueños crean lo que hace falta (`Creates`, `Prepares`) y se guardan los identificadores.
3. Se toma la **huella de la base**: filas y `CHECKSUM_AGG(BINARY_CHECKSUM(*))` de cada tabla.
4. Las cuentas ajenas hacen todas las peticiones: tienen que recibir 403 o 404 (401 sin sesión).
5. Se compara la huella: ninguna petición rechazada puede haber cambiado nada.
6. El dueño hace cada petición, en orden y con los borrados al final: si a él tampoco le sale, la prueba no sirve.

Una cabecera `X-Probe` y `EndpointRecorder` comprueban que cada petición la atendió el endpoint que dice probar (un 404
de una ruta mal escrita no pasa por bueno). Todos los fallos se recogen y se informan juntos, en español.

Variantes, cada una con su comentario en la prueba:

- **`Shows(secreto)`**: listas y páginas que responden a cualquiera con lo que puede ver (la búsqueda, la página del
  partido, la ficha de un jugador). El dueño tiene que ver el secreto (un identificador de lo de B) y los demás pueden
  recibir 200, pero sin él.
- **`OwnerStopsAt(código)`**: cuando el dueño no puede completar la petición en las pruebas (el análisis de vídeo
  apagado, sin cuenta de cobro, sin acuerdo en el cambio de horario), vale que se pare en esa regla de negocio, que el
  caso de uso comprueba después del acceso. Los demás tienen que quedarse antes.
- **`StrangersStopAt(código)`**: una regla con la que los demás también quedan fuera sin tocar nada de B (pedir para lo
  suyo algo que no le corresponde: «ese equipo no forma parte del club»).
- **`IgnoringOthers()`**: lotes que se quedan con lo de quien llama e ignoran lo demás (marcar avisos como vistos): a
  los otros les sale bien, pero la huella de la base demuestra que no cambió nada.
- **`Strangers`**: quién prueba. Por defecto, las cuentas del club A y quien no ha iniciado sesión; para lo personal
  (avisos, seguimientos, la biblioteca del técnico, las sesiones de pago) todas las demás cuentas, también las de B.

## Ejecutarlas

```powershell
$env:TT_RUN_LOCAL_SQL_TESTS = "1"; dotnet test tests/Atilen.Api.Tests
```

En local usan el SQL Server del equipo con la seguridad de Windows; en GitHub Actions, el contenedor de SQL Server del
flujo (`TT_TEST_SQL`). Tardan unos 10 s. Para comprobar que detectan un fallo, basta con quitar la comprobación de
acceso de un caso de uso (por ejemplo, `TrainingAccess.SquadForViewerAsync` en `ListExercises`): la prueba falla con
«ClubA recibe 200 (debía ser 403 o 404)».

## Al añadir un endpoint

- Si recibe el identificador de algo de un club o de una cuenta (en la ruta, en la consulta o en el cuerpo), su prueba
  va en el archivo de su área en `Isolation/Probes` (plantilla, entrenamientos, lesiones, partidos de la plantilla,
  club, taquilla, técnico, cuenta, pases, licencias, partidos).
- Si no, va en `OpenEndpoints` con el porqué.
- Lo que la prueba necesite y no se pueda crear por la API se siembra en `WorldSeeder`.

## Lo que se sabe

- La foto y el perfil del técnico son públicos (los documentos de sus títulos no); las fotos de los jugadores y de las
  fichas solo las ven los de dentro de la plantilla (`PhotoAccess`).
- `GetMatchVideosProgress` no vuelve a mirar permisos: solo da el estado y el avance de compresión de los vídeos cuyos
  identificadores se le pasan, que solo da `ListMatchVideos` a quien puede verlos.
- Quitar o cambiar el espacio de un equipo que no es del club responde 422 (`club.team_not_in_club`), no 403: es un
  rechazo igual y no cambia nada.
- El servicio de vídeo (`Atilen.Videos`, 47 endpoints) todavía no tiene esta batería.
