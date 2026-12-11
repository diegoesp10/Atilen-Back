# Correo

Lo que la app manda por correo (el enlace para poner una contraseña nueva, el aviso de que ha cambiado, los cambios de
horario acordados, a la federación con copia a los dos clubes y con `Reply-To` a ellos, y los avisos al administrador
de un trabajo que falla, un aviso de la pasarela que no se aplica o un cobro rechazado, a `Alerts:Email`) se
encola con `IEmailOutbox` (Application) y sale por detrás: quien lo pide no espera al servidor de correo. La cola
(`EmailOutbox`, `Infrastructure/Email`) es un canal en memoria de `Email:QueueCapacity` (500) correos; la vacía
`EmailOutboxWorker`, solo en la API, de uno en uno. Un fallo pasajero (el servidor no responde, un 4xx) se reintenta a
los 10 s, al minuto y a los 5 minutos; uno definitivo (dirección o remitente rechazados, usuario o contraseña del
servidor mal, un certificado que no vale) se descarta. El registro nunca guarda la dirección entera (`d***@ejemplo.com`)
ni el contenido, que lleva el token. Los textos están junto a cada función (`PasswordResetEmails`,
`AccountVerificationEmails`, `RescheduleEmails`, `AdminAlertEmails`), cada uno en texto y en HTML diciendo lo mismo.

**El diseño de los correos** es uno para todos: `Application/Common/Email/EmailLayout.cs` (`Page`, con `Paragraph`,
`Button`, `Note`, `Facts` y `LinkFallback`). Cabecera azul con el degradado de la web, el logotipo y el lema, una línea
dorada, el contenido sobre blanco (etiqueta, título y cuerpo) y el pie; tablas y estilos en línea (lo único que
respetan todos los programas, también Outlook, que se queda con el azul liso), botón «a prueba de balas», el texto de la
lista de correos (preheader) y, en el móvil, márgenes estrechos y el botón a todo el ancho. El logotipo
(`Infrastructure/Email/atilen-logo.png`, 112 × 112, recurso del ensamblado) va dentro de cada correo como imagen
relacionada (`cid:logo@atilen`, lo añade `EmailComposer`), así se ve aunque el programa bloquee las imágenes de fuera.
Cada correo sale con `Reply-To` a `Email:ReplyTo` (`soporte@atilen.com`) salvo que diga otro (el acuerdo de un cambio
de horario, a los clubes).

`Email:Provider` y `Email:OnlyTo` eligen cómo sale cada correo (`RoutingEmailSender`, con `EmailOptions.RouteFor`):

- **`folder`**: no sale del equipo. Cada correo queda como `.eml` en `Email:Folder`
  (`data/mail`, que no se versiona; la ruta completa sale en el log al arrancar) y se abre con cualquier programa de
  correo o con el Bloc de notas. En Docker es `mail/` del volumen de datos del entorno; desde Windows,
  `\\wsl.localhost\docker-desktop\mnt\docker-desktop-disk\data\docker\volumes\<volumen>\_data\mail` (`Start-Docker.ps1`
  la escribe al acabar).
- **`smtp`** (todos los entornos: es lo que trae `appsettings.json`): por el SMTP de Zoho Mail (`smtppro.zoho.eu`,
  465 con `SslOnConnect`; el centro de datos de la UE), con MailKit (licencia MIT) y siempre cifrado
  (`Email:Smtp:Security` = `StartTls`, 587, o `SslOnConnect`, 465; sin cifrar no arranca el envío). Sale de
  `no-responder@atilen.com` (`Email:From`), que tiene que ser un alias del buzón: Zoho solo deja mandar con la
  dirección del buzón o uno de sus alias. El buzón (la dirección completa) y una **contraseña específica de
  aplicación** (accounts.zoho.eu → Seguridad → Contraseñas específicas de la aplicación; nunca la del buzón) van en
  `TT_SMTP_USER` y `TT_SMTP_PASSWORD` del `.env` del entorno (los pasa `compose.yaml` a todos) o en los user-secrets
  (`Email:Smtp:UserName`, `Email:Smtp:Password`); nunca en el repositorio. Zoho limita los envíos a direcciones de
  fuera según la reputación de la cuenta (de 50 a 500 por hora): si se pasa, responde 5xx y ese correo se descarta.
  - **Pruebas** (Development y FakeDatos, `Email:OnlyTo = ["@atilen.com"]`): solo salen los correos a esas
    direcciones o dominios (los alias de atilen.com llegan al buzón; las cuentas inventadas de FakeDatos, que son
    `@datosfake.test`, nunca reciben nada); los demás quedan en la carpeta como con `folder`. Sin `TT_SMTP_USER`, todos
    a la carpeta: así se trabaja sin el buzón. Para probar con direcciones de fuera (un Gmail propio, para ver si llega
    a la bandeja o al spam), `TT_EMAIL_TEST_TO` en `.env.development` o `.env.fakedatos`, separadas por comas: la pasan
    `compose.development.yaml` y `compose.fakedatos.yaml` como `Email:OnlyTo:1` (en Visual Studio, el mismo ajuste en
    los user-secrets), así ninguna dirección personal va al repositorio.
  - **Todos** (Pilot y Production, `OnlyTo` vacía): salen todos. Sin el buzón no sale ninguno.

`Email:WebUrl` es la web a la que llevan los enlaces (en Docker la pone `compose.yaml` con `TT_PUBLIC_URL`) y
`Email:FromName`, el nombre del remitente («Atilen»). Si falta algo (la web, el servidor, el remitente o, fuera de
pruebas, el buzón), la API arranca igual, lo avisa en el log y no manda nada: `POST /api/auth/password/forgot` responde
503 `email.unavailable` y el alta sigue sin mandar el correo para verificar la cuenta (se pide después desde la cuenta).

**Probar el envío.** La pestaña «Correo» de la administración (`GET /api/admin/email`) dice cómo está en ese entorno
(`folder`, `test` o `live`, servidor, remitente, respuestas, la lista de pruebas, si el buzón está puesto y, si no puede
salir ninguno, por qué) y `POST /api/admin/email/test` (`SendTestEmailsCommand`, `EmailSamples`) manda en el momento,
sin la cola ni reintentos (`IEmailDelivery`), un ejemplo de cada correo (verificar la cuenta, contraseña nueva,
contraseña cambiada, cambio de horario a la federación y los avisos al administrador: copia de seguridad fallida, trabajo
con errores, cobro rechazado y solicitud de piloto) a la dirección que se elija, con «Prueba ·» en el asunto y
enlaces que no valen; de cada uno dice si el servidor lo aceptó, si se quedó en la carpeta (y por qué) o qué falló
(`EmailErrors`: remitente que no es un alias, usuario o contraseña que no valen, servidor que no responde, el límite de
envíos). Para probarlo en FakeDatos: el buzón y su contraseña de aplicación en `.env.fakedatos`, volver a arrancar la
API y mandar las pruebas a una dirección `@atilen.com` (o darse de alta con una y pedir «¿Has olvidado tu
contraseña?»).

**Verificar la cuenta.** Darse de alta no verifica: al terminar el alta (club, cuerpo técnico o jugador) se manda al
correo de la cuenta un enlace `{Email:WebUrl}/verificar-cuenta#token` y solo abrirlo la verifica, desde ese momento
(`VerifiedAt` en `Clubs`, `Coaches` o `Players`; `EmailConfirmed` en Identity). Es el token de confirmación de correo
de Identity con su propio proveedor (`VerificationLinkTokenProvider`, 7 días: `AccountVerificationPolicy.LinkLifetime`),
con la `SecurityStamp` dentro como el de la contraseña (deja de valer si cambia la contraseña) y sin nada guardado en
la base; abrirlo otra vez no cambia la fecha. Si no llegó o caducó, la cuenta pide otro (`POST /api/auth/verification`,
desde el aviso «Verifica tu cuenta» de su campanita, que el frontal saca del propio `verifiedAt` de la cuenta sin guardar nada en `Alerts`, o desde la tarjeta del mismo nombre en su configuración) y el administrador se lo puede reenviar a un club; como mucho uno cada 2 minutos y 5 al día por cuenta. La insignia de
verificado sale con el nombre del club, del técnico o del jugador; en la ficha de un jugador del proveedor, si alguna
de sus fichas está vinculada a una cuenta verificada. La migración `AccountVerification` deja verificadas desde su alta
las cuentas inventadas de FakeDatos (`@datosfake.test`) y sin verificar las de verdad que hubiera, que lo piden desde
su cuenta.

**Contraseña olvidada.** El enlace lleva detrás de `#` (así el navegador no lo manda al servidor al abrir la página ni a
otras webs en el `Referer`) el id de la cuenta y el token de Identity (`DataProtectorTokenProvider`, 1 hora:
`PasswordPolicy.ResetLinkLifetime`), firmado y cifrado con Data Protection y con la `SecurityStamp` dentro: deja de
valer al usarlo o en cuanto cambia la contraseña, y no se guarda nada en la base. Las claves de Data Protection van en
`DataProtection:KeysDirectory` (en Docker, `/app/keys`, un volumen que solo monta la API: `TT_KEYS_VOLUME`, por defecto
el del entorno con `-keys` en vez de `-data`), para que reiniciar o reconstruir la API no deje sin valor los enlaces ya
mandados; en Windows, además, cifradas con DPAPI. En Docker van sin cifrar (.NET lo avisa en el log al arrancar): las
protege que solo la API monte el volumen y que solo pueda leerlo su usuario. Sin ese ajuste, donde las deja .NET (en
Visual Studio, el perfil del usuario de Windows). Límites: por IP, con el limitador de ASP.NET Core
(`PublicRateLimits`: 5 peticiones del enlace cada 15 minutos y 20 comprobaciones o cambios), y por cuenta
(`PasswordResetLimiter`: un correo cada 2 minutos y 5 al día, sin que la respuesta cambie); los dos, en memoria: un
reinicio de la API los pone a cero. La cuenta del administrador no se recupera así.
