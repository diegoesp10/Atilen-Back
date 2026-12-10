# Arquitectura

## Capas

| Proyecto | Responsabilidad | Depende de |
|---|---|---|
| `Atilen.Domain` | Entidades, value objects, reglas de negocio, eventos de dominio y contratos de persistencia (`ISquadStore`, `IClubStore`, `ICoachAppointmentStore`, `IOfficialSheetStore`, `IMatchVideoStore`, `ILicenseStore`, `IMatchPassStore`...). Sin frameworks. | — |
| `Atilen.Application` | Casos de uso (commands/queries con handlers), DTOs, validación (FluentValidation), cálculo de estadísticas, reglas de acceso a cada plantilla (`SquadAccess`) y puerta de licencias (`LicenseGate`), comparador de actas, los orquestadores de la compresión (`VideoProcessor`) y del análisis de vídeos (`VideoAnalysisProcessor`) y abstracciones que implementa la infraestructura (`IIdentityService`, `ITokenService`, `ICurrentUser`, `IFootballDataProvider`, `IOfficialSheetProvider`, `IRealData`, `IVideoStorage`, `IVideoTranscoder`, `IVideoAnalyzer`, `IVideoTickets`, `ILicensePaymentGateway`, `IPaymentGateway`, `IClubPayoutProvider`...). | Domain |
| `Atilen.Repository` | Fachada entre la API y la aplicación: una interfaz por recurso (`IAuthRepository`, `IClubsRepository`, `ICoachesRepository`, `ISquadsRepository`, `IPlayersRepository`, `ITrainingsRepository`, `ICompetitionsRepository`, `ITeamsRepository`, `IMatchesRepository`, `IVideosRepository`, `IVideoAnalysisRepository`, `IStatsRepository`, `IRefereesRepository`, `IPassesRepository`, `ILicensingRepository`, `IAttendanceRepository`, `IPersonalRepository`, `IAlertsRepository`, `ISearchRepository`, `IPresenceRepository`, `IPrivacyRepository`, `IModerationRepository`, `IAdminRepository`) que despacha el command/query correspondiente. Cada endpoint la llama en una línea. Las que tocan el almacén de R2 (`IVideosRepository`, `IHighlightsRepository`, `IVideoAdminRepository` e `IRefereeClipMediaRepository`, el vídeo y la portada de las jugadas adjuntas a las notas) solo las usa el servicio de vídeo: la API no tiene la clave del bucket (lo vigila `VideoStorageBoundaryTests`). | Application |
| `Atilen.Infrastructure` | EF Core + SQL Server con dos contextos (`AppDbContext`, la base del entorno; `RealDataDbContext`, la de datos reales, con su bloqueo y su copia), ASP.NET Identity, emisión de JWT, proveedores de datos de fútbol, lector de actas y sanciones de asturfutbol.es, OpenStreetMap (Nominatim) para los campos, el planificador de trabajos (`JobScheduler`) y sus workers, las copias de seguridad y su prueba de restauración (`Backups/`, también la línea de órdenes `copias`), almacenamiento de vídeos en Cloudflare R2 (`R2VideoStorage`), ffmpeg (`FfmpegTranscoder`), el analizador como proceso externo (`UvVideoAnalyzer`), tickets de reproducción y las pasarelas: licencias con Stripe o simulada; pagos de los pases y cobros de los clubes, simulados. `AddInfrastructure` registra todo (la API); `AddInfrastructureCore`, lo mismo sin los trabajos en segundo plano (el servicio de vídeo). | Application |
| `Atilen.Hosting` | Lo común de los dos procesos web: autenticación JWT (con la huella de la sesión) y políticas, usuario de la petición (`ICurrentUser`), errores como `ProblemDetails` (también los del propio framework: `FrameworkProblems`), cabeceras de seguridad, límite de llamadas, puerta de licencias (`RequireLicense`), salud y documento OpenAPI nativo + referencia Scalar (cada proceso pone su título y su flujo). | Application, Infrastructure |
| `Atilen.Api` | Minimal APIs agrupadas por recurso y composición de dependencias; aplica las migraciones de las dos bases y lanza los trabajos en segundo plano. | Repository, Hosting |
| `Atilen.Videos` | **Servicio de vídeo**: Minimal APIs bajo `/media` (subida por trozos, tickets, reproducción y descarga por rangos, borrado), el worker que comprime con ffmpeg y el reparto de la cola de análisis al trabajador de análisis (`/media/analyzer`, con su propia clave). Mismas capas, misma base y mismos permisos que la API; otro proceso para que el vídeo no la cargue. | Repository, Hosting |
| `Atilen.AnalysisWorker` | **Trabajador de análisis**: proceso de consola para el equipo con la GPU, sin web y sin base. Pide trabajo al servicio de vídeo por HTTPS con su propia clave (`/media/analyzer`), baja el vídeo con un enlace firmado (o lo lee del volumen de Docker si la app corre en el mismo equipo), lanza el analizador (`UvVideoAnalyzer`), cuenta cómo va y devuelve la propuesta. Lo arranca `Start-Analyzer.ps1`. | Infrastructure |
| `Atilen.Analisis` | **Analizador de vídeo «Ojeador»** (Python, GPU; su versión es la de `pyproject.toml` y `uv.lock`): detecta y sigue jugadores y balón, separa equipos, calibra el campo, lee los dorsales y saca posesión, eventos y un acta propuesta (`acta-propuesta.json`) a partir del vídeo del partido; con `--llm` (apagado por defecto: la app no lo pide) un modelo de lenguaje (Claude u Ollama) confirma eventos y redacta. La app lo lanza desde el trabajador de análisis (`Atilen.AnalysisWorker` → `UvVideoAnalyzer`, configuración `AnalysisWorker:*`; ver *Análisis del vídeo*) y tiene un visor aparte (`Start-Visor.ps1`). Ver su [README](../src/Atilen.Analisis/README.md) y [docs/lector-videos.md](lector-videos.md). | — |

Flujo de una petición:

```
Endpoint ──(1 línea)──▶ Repository (fachada) ──▶ Application (validación + handler) ──▶ Domain
                                                        ▲
                                     Infrastructure (stores EF Core, Identity, proveedor de datos)
```

## Documentación OpenAPI

La documentación la genera el soporte nativo de .NET (`Microsoft.AspNetCore.OpenApi`) a partir de los propios
endpoints y sus metadatos, sin Swashbuckle. Al arrancar, la raíz (`/`) redirige a la referencia.

| Ruta | Qué es |
|---|---|
| `/openapi/v1.json` | El documento **OpenAPI 3.1**: la fuente de verdad. Sirve para importarlo en Postman/Bruno/Insomnia o generar clientes tipados (`kiota`, `nswag`, `openapi-generator`). |
| `/docs` | Referencia interactiva renderizada con Scalar a partir del documento: endpoints agrupados por recurso en el orden del flujo de uso, cuerpo y parámetros de cada operación, respuestas posibles, ejemplos de cliente (C#/HttpClient por defecto, curl, fetch...) y autenticación Bearer para probar los endpoints protegidos. |

Cada operación lleva `operationId`, resumen, descripción con las reglas de negocio que aplica y los códigos de
error documentados; solo los endpoints protegidos muestran candado. Los campos de los cuerpos (`RegisterCommand`,
`CreateAppointmentRequest`, `RedeemAppointmentCommand`, `SquadPlayerRequest`, `MatchSheetRequest`, `JoinSquadAsPlayerCommand`...)
están descritos uno a uno con `[Description]`. El documento se enriquece con transformadores (`Hosting/OpenApiDocs.cs`):
título y descripción con el flujo de uso (los de cada proceso, en `Api/Infrastructure/ApiDocs.cs` y
`Videos/Infrastructure/MediaDocs.cs`), esquema Bearer y candado/401 solo en operaciones con `RequireAuthorization()`.

Disponibilidad por entorno (sección `OpenApi` de la configuración):

- **Development y FakeDatos**: siempre publicada y sin autenticación (salvo que configures `OpenApi:BasicAuth`, que entonces también aplica).
- **Otros entornos**: desactivada por defecto. Para exponerla en producción hay que habilitarla **y** protegerla con
  Basic Auth; sin credenciales no se publica (y se registra un aviso). Tanto `/docs` como `/openapi` piden usuario y
  contraseña:

```bash
OpenApi__Enabled=true OpenApi__BasicAuth__Username=docs OpenApi__BasicAuth__Password='una-contraseña-larga' dotnet run --project src/Atilen.Api
```

`OpenApi:RoutePrefix` cambia la ruta de la referencia (por defecto `docs`).
