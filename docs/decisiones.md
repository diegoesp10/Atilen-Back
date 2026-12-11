# Decisiones y siguientes pasos sugeridos

- **Identidad separada del dominio**: Identity gestiona credenciales; `Player`, `Coach` y `Club` son los agregados de negocio.
- **El acceso del cuerpo técnico lo da el club**: solo un técnico con un nombramiento vigente escribe en una plantilla
  (el club la consulta), y nunca más allá de la temporada. Solo hay una cuenta por club y, mientras dure la beta
  cerrada, un club solo se da de alta con una invitación del administrador para ese club
  (`Registration:ClubInviteRequired`); sin ella, el primero que elige ese nombre se lo queda.
- **La plantilla es el límite de privacidad**: actas internas, estadísticas, lesiones y vídeos pertenecen a la `Squad`;
  nada sale de ella salvo con un pase de un partido, que dan el club o su primer entrenador (hacerla pública solo deja que
  otros lo pidan). Los códigos personales de las fichas los genera el cuerpo técnico vigente.
- **Roles del staff**: todos los miembros vigentes del cuerpo técnico registran actas y llevan la plantilla, pero
  abrirla hacia fuera (la visibilidad, dar y revocar pases) se reserva al primer entrenador y al club
  (`Squad.CanGrantAccess`). Si hiciera falta, el siguiente paso sería repartir por rol el resto (lesiones al fisio,
  vídeos al analista...).
- **Pagos y vídeo**: probar de punta a punta Stripe en las licencias (Production ya usa Stripe desde el 05-12-2026;
  Development, FakeDatos y Pilot, la simulada); una pasarela real para el cobro de los pases y los cobros de los clubes
  (Stripe Connect), en lugar de `FakePaymentGateway` y `SimulatedPayoutProvider`; el bucket de R2 de publicación (hoy
  solo el de pruebas, con una carpeta por entorno; al crearlo, aplicarle sus reglas con
  `.\infra\r2\Set-R2Lifecycle.ps1 -Bucket atilen-videos`) y la retransmisión en directo.
- **Estadísticas**: importar las estadísticas oficiales por jugador que publica SportsPress en los eventos jugados.
  La comparativa en la liga (`GetLeagueComparisonQuery`) usa las mismas plantillas que las medias del panel del
  jugador: la suya y las abiertas a solicitudes, y de esas solo nombra a quien ha hecho público su perfil. Los pesos de la nota están en `PerformanceRating` y se pueden afinar
  con datos reales (por ejemplo, contrastándolos con las puntuaciones que publica la web en las convocatorias).
- **Sesiones**: token de acceso corto y renovación con una cookie HttpOnly de un solo uso (rotación con margen y
  detección de reutilización, `AuthSessions` en Infrastructure/Identity); la huella de la contraseña (`sst`) sigue
  cortando al momento los tokens de antes de cambiarla. La contraseña olvidada se recupera con un enlace al correo
  ([*Correo*](correo.md)).
- **Copias de seguridad** (10-12-2026; [*Copias de seguridad*](copias-de-seguridad.md)): completas cada 6 h, cifradas
  por la propia API y guardadas fuera del servidor (bucket `atilen-copias` de R2, en la UE), con una prueba de
  restauración automática cada semana. Las bases pasan a recuperación SIMPLE: sin copias del registro de transacciones,
  lo más que se perdería son esas 6 h, a cambio de no tener que vigilar el registro (con FULL crecía sin parar).
  Production no arranca sin ellas. Falta crear el bucket y su token, aplicarle sus reglas
  (`.\infra\r2\Set-R2Lifecycle.ps1 -Bucket atilen-copias`) y el bloqueo de objetos, y que un monitor externo vigile
  `/api/health`.
- **Aislamiento entre clubes** (10-12-2026; [*Aislamiento entre clubes*](aislamiento-entre-clubes.md)): el acceso se
  sigue comprobando en cada caso de uso, sin un filtro de club automático en todas las consultas (`HasQueryFilter`):
  muchas consultas cruzan clubes a propósito (la liga, los pases, los cambios de horario, las valoraciones de árbitros)
  y un filtro global obligaría a saltárselo en todas ellas. A cambio, `tests/Atilen.Api.Tests` prueba todos los
  endpoints con cuentas de otro club y falla si uno nuevo no tiene su prueba ni su motivo para no tenerla.
- **Registro de actividad** (10-12-2026; [*Datos personales*](datos-personales.md)): las acciones delicadas se guardan
  en una tabla propia con su plazo (2 años; las bajas, 5), en la misma transacción que el cambio, y las del
  administrador las anota un middleware a partir del resumen de cada endpoint, para que ninguno nuevo se quede fuera.
  Sin el cuerpo de las peticiones: el registro dice qué se hizo, no repite los datos.
- **Purga de los plazos** (10-12-2026; [*Datos personales*](datos-personales.md#plazos-de-conservación)): los plazos van
  en un solo sitio (`RetentionPeriods`) y los cumple el trabajo diario con un `DELETE` por tabla, sin cargar entidades.
  La plantilla de un club cerrado se borra entera al año, salvo las compras y los cobros, que no cuelgan de ella y
  siguen sus 6 años; los pases se van con ella porque sin plantilla no dan acceso a nada, y la compra queda en la venta y
  en el movimiento del saldo. Los archivos de los vídeos los borra el servicio de vídeo, el único con la llave del
  almacén, y la API espera a que no quede ninguno para borrar la plantilla: así no hace falta una cola de archivos entre
  los dos procesos ni que la API tenga la clave. Los 6 años de un club cerrado cuentan desde el cierre (desde entonces
  no se mueve dinero) y los de una cuenta borrada en un club que sigue, desde cada compra; ahí solo se borra el nombre,
  porque el saldo del club es la suma de sus movimientos.
- **Darme de baja** (10-12-2026; [*Datos personales*](datos-personales.md)): la baja se confirma con la contraseña y se
  cumple a los 30 días, pero la cuenta deja de usarse al momento: quien la pidió sin querer (o quien usó su sesión) puede
  cancelarla entrando. El jugador se queda en la plantilla como un jugador que causa baja, sin enlace a la cuenta, porque
  es el historial del club; sus lesiones sí se borran, porque se anotaron con su consentimiento. El club no se borra:
  se cierra con sus plantillas, que nadie ve, por si vuelve; el nombre queda libre (índice único filtrado a los abiertos)
  y la plantilla se reabre cuando alguien reclama el equipo. Un club con saldo de los pases tiene que cobrarlo antes,
  para no dejar dinero sin dueño.
- **Entrar con huella o cara** (11-12-2026; [*Endpoints*](endpoints.md)): passkeys de WebAuthn con lo que trae
  ASP.NET Core Identity 10 (`PasskeyHandler` y la tabla `AspNetUserPasskeys` del esquema 3), sin librerías de fuera ni
  reconocimiento propio con la cámara: la huella y la cara las comprueba el dispositivo y nunca salen de él, así que
  Atilen no trata datos biométricos (artículo 9 del RGPD); guarda la clave pública, el contador de firmas y si está
  sincronizada. Es opcional y la contraseña sigue valiendo siempre (es la forma de recuperar la cuenta). No se usan los
  métodos de `SignInManager`, que guardan el reto en una cookie de autenticación: la API va con JWT, así que el reto se
  queda en el servidor (`PasskeyChallenges`, en memoria, de un solo uso, 5 minutos y atado a la cuenta en el alta), como
  los tickets de vídeo. Darla de alta pide la contraseña (quien la tenga entrará sin ella: una sesión olvidada abierta
  no basta) y avisa por correo; entrar con ella respeta el bloqueo por intentos y la baja pendiente, como la
  contraseña, y deja fuera al administrador, que tiene su segundo paso. Se exige que el dispositivo verifique a la persona
  y que la passkey quede guardada en él (`required`): así se entra sin escribir el email. El dominio (`Passkeys:ServerDomain`)
  es el de cada petición mientras no se configure; en una IP no hay passkeys, por eso el frontal no las ofrece en
  `http://127.0.0.1:8180`. Una sola instancia: con varias, los retos pasarían a una caché compartida.
- **Descargar mis datos** (10-12-2026; [*Datos personales*](datos-personales.md)): un ZIP con un JSON legible por
  máquina, los ficheros propios (foto y documentos) y un LEEME en español, en vez de un PDF: sirve a la vez para leerlo y
  para llevárselo a otro servicio. Los vídeos van como lista para que la descarga no pese gigas; se descargan uno a uno
  en la web. Se genera al momento (sin cola ni correo) porque cabe en pocos segundos; si algún día no, pasaría a un
  trabajo con aviso al terminar.
- **Acta interna sin pisar a nadie** (10-12-2026; [*Dominio*](dominio.md)): cada línea lleva su versión y la web manda
  solo las que ha cambiado, cada una con la versión sobre la que se escribió. Lo que otro guardó mientras tanto en otras
  líneas no choca; en la misma, se rechaza todo el envío y la web enseña las dos para elegir, en vez de unir campo a campo
  (dos técnicos que cambian los goles de un jugador quieren saberlo). Una versión con el id de la línea y no una marca de
  tiempo, porque un reloj no distingue dos guardados en el mismo instante y la línea borrada y vuelta a crear empezaría
  otra vez. Lo que llega sin versión (el volcado del vídeo, las sugerencias aprobadas) se escribe como antes.
- **Infra**: eventos de dominio con outbox (ya hay punto de extensión en `AppDbContext.SaveChangesAsync`) y, con varias
  instancias, contadores del límite de llamadas compartidos (Redis).
