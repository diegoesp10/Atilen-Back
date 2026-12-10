# Atilen · Backend

API de **Atilen**, la plataforma con la que un club de fútbol de categoría absoluta (amateur, regional y
nacional) se gestiona entero, del vestuario a la taquilla: sus técnicos y sus plantillas, los entrenamientos y las
convocatorias, el acta de cada partido con su vídeo y la nota de cada jugador, la taquilla, los pases entre clubes y la
nota a los árbitros. Lo público de cada liga (calendario, clasificación, actas oficiales, previsor de resultados, aciertos
de la previa y notas de los árbitros) se consulta sin cuenta.

- **Club**: vincula sus equipos y da de alta a sus técnicos temporada a temporada mediante **nombramientos** con un
  código de acceso. Lleva su licencia y su espacio de vídeo, la **taquilla** de sus partidos en casa (también en directo
  desde la puerta), los **pases** (los da, los vende y cobra su saldo) y la nota al equipo arbitral de sus partidos.
  Consulta todo lo de sus plantillas, pero no lo escribe, y ve la agenda de todos sus equipos junta.
- **Cuerpo técnico** nombrado: gestiona la plantilla de su equipo (fichas importadas de futbolasturiano.es o añadidas a
  mano, lesiones, entrenamientos, convocatorias) y, tras cada partido, registra el **acta interna**: minutos, goles,
  asistencias, tiros, tarjetas... de cada jugador; la **nota** no la pone nadie: se calcula con esos datos. Esa acta se
  **compara con el acta oficial** que publica la federación (asturfutbol.es) y, si el equipo graba el partido, el cuerpo
  técnico puede **subir el vídeo** (lo atiende el **servicio de vídeo**, un segundo proceso que lo sirve y lo comprime
  sin bajar de 1080p; el analizador **Ojeador** propone con él el acta interna), que su plantilla ve gratis y quien
  tenga un pase del partido.
- **Jugador**: se da de alta con el código personal de su ficha y ve cuánto aporta: a nivel individual, a su equipo y
  frente al resto de la liga; tiene la agenda de su equipo y firma sus convocatorias.
- **Sin club**: jugadores y entrenadores también pueden darse de alta con una licencia individual para sus herramientas
  propias (seguimiento de equipos y jugadores y, el entrenador, su biblioteca, su planificación y la previa de cualquier
  partido).

Lo interno de cada plantilla es **privado**: de fuera solo se ve con un **pase** del partido, que el club o su cuerpo
técnico manda directamente a una cuenta (otro club, un técnico o un jugador) o da a quien se lo pide desde la app, si la
plantilla lo permite.

El frontend vive en su propio repositorio: [Atilen-Front](https://github.com/diegoesp10/Atilen-Front).

## Arranque rápido

Requisitos: .NET 10 SDK y una instancia de **SQL Server** (2019 o posterior; vale Express, Developer o LocalDB).
`global.json` fija el SDK en .NET 10 (con varios instalados, el más nuevo de .NET 10), para que los análisis y el
formato sean los mismos en local, en Docker y en la CI, y `Directory.Build.props` trata los avisos de compilación como
errores: un aviso no llega a develop. El idioma, el formato (`.editorconfig`, que la CI comprueba con `dotnet format`)
y cómo se reparte el código en archivos están en [docs/convenciones.md](docs/convenciones.md).

```bash
dotnet run --project src/Atilen.Api --launch-profile http
```

La API escucha en `http://localhost:5080`; la referencia OpenAPI en `http://localhost:5080/docs` y el documento en
`http://localhost:5080/openapi/v1.json`. Los vídeos (subida, reproducción, descarga y compresión) los atiende el
**servicio de vídeo**, otro proceso de la misma solución que se arranca aparte (en Visual Studio, los dos proyectos a la
vez) y escucha en `http://localhost:5081` con su propia referencia en `/docs`; para comprimir necesita `ffmpeg` en el
PATH (`winget install Gyan.FFmpeg`; sin él los vídeos se quedan en cola, tal cual se subieron):

```bash
dotnet run --project src/Atilen.Videos --launch-profile http
```
Al arrancar crea las dos bases de datos si no existen (la del entorno y la de datos reales que comparten todos,
`atilen_DatosReales`), aplica sus migraciones pendientes y, si este proceso es el que descarga (ver [*Datos reales
compartidos*](docs/configuracion.md#datos-reales-compartidos)), sincroniza las ligas con el proveedor configurado y lo copia a la base del entorno: una base de datos
vacía queda lista para usar con los datos reales en unos minutos. Las cadenas de conexión de desarrollo
(`appsettings.Development.json`) apuntan a la instancia local por defecto con autenticación de Windows:
`Server=localhost;Database=Atilen;Trusted_Connection=True;TrustServerCertificate=True;Encrypt=True` y, para los
datos reales (`ConnectionStrings:RealData`), la misma con `Database=atilen_DatosReales`. Para otra instancia
(`localhost\SQLEXPRESS`, `(localdb)\MSSQLLocalDB`) o con usuario y contraseña, cámbialas ahí o en
`ConnectionStrings__Default` y `ConnectionStrings__RealData` (ver [*Configuración y secretos*](docs/configuracion.md)). Por defecto usa
**futbolasturiano.es** (datos reales de las ligas asturianas, ver [*Datos de fútbol*](docs/datos-de-futbol.md)); sin red se puede cambiar a
`FootballData:Provider = "fake"`, que genera tres ligas ficticias.

En `src/Atilen.Api/Atilen.Api.http` hay peticiones de ejemplo del flujo principal (altas, también sin
club; club y nombramientos; plantilla, acta y comparador; subida del vídeo al servicio de vídeo; pases; jugador;
administración); el resto de rutas está en la referencia de `/docs`.

## Documentación

- [Arquitectura](docs/arquitectura.md): las capas y lo que hace cada proyecto, el flujo de una petición y la documentación OpenAPI
- [Dominio](docs/dominio.md): entidades, reglas de negocio y decisiones del modelo
- [Casos de uso (endpoints)](docs/endpoints.md): todas las rutas de la API con quién puede usarlas y qué devuelven
- [Licencias, pases y cobros](docs/licencias-pases-y-cobros.md): licencias y su precio, pases, saldo y cobros del club, taquilla y agenda del club
- [Cambios de horario](docs/cambios-de-horario.md): el canal con el rival y el envío a la federación
- [Datos de fútbol](docs/datos-de-futbol.md): ligas, grupos y proveedor de datos, temporadas y el acta pública de asturfutbol.es
- [Cookies y analítica propia](docs/cookies-y-analitica.md): qué se guarda en el navegador y la analítica sin terceros
- [Trabajos en segundo plano](docs/trabajos.md): el planificador, cada trabajo y la página /jobs
- [Vídeos de partido](docs/videos.md): subida, compresión, reproducción, espacio y el análisis con el Ojeador
- [Docker](docs/docker.md): imágenes, compose de cada entorno y Start-Docker.ps1
- [Copias de seguridad](docs/copias-de-seguridad.md): qué se copia, cifrado, retención, prueba semanal de restauración y cómo restaurar
- [Configuración y secretos](docs/configuracion.md): dónde está la configuración de cada entorno, los datos reales compartidos y las claves
- [Migraciones y tests](docs/migraciones-y-tests.md): cómo se crean y prueban las migraciones y qué cubren los tests
- [Datos personales y registro de actividad](docs/datos-personales.md): qué acciones delicadas se anotan, el visor del administrador y los plazos de conservación
- [Aislamiento entre clubes](docs/aislamiento-entre-clubes.md): la batería que prueba cada endpoint con cuentas de otro club y obliga a cubrir los nuevos
- [Errores](docs/errores.md): códigos de error y sus mensajes en base de datos
- [Correo](docs/correo.md): correos transaccionales y su configuración
- [Notificaciones push](docs/notificaciones-push.md): suscripciones, tipos de aviso y envío
- [Límite de llamadas y bloqueos](docs/limites.md): límites por IP y por cuenta y bloqueos
- [Decisiones y siguientes pasos](docs/decisiones.md): decisiones de fondo y lo que queda por hacer
- [Convenciones](docs/convenciones.md): idioma, formato y cómo se reparte el código en archivos
- [Lector de vídeos](docs/lector-videos.md): notas de diseño del Ojeador
- [El Ojeador](src/Atilen.Analisis/README.md): el analizador de vídeo en Python
