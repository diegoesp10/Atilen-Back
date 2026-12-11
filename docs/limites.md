# Límite de llamadas y bloqueos

`ClientThrottlingMiddleware` (`Atilen.Hosting`, en la API y en el servicio de vídeo) con `ClientThrottle`
(Infrastructure/Security) cuenta en memoria las llamadas a `/api` y `/media` por IP y por IP + endpoint (método +
patrón de ruta) en ventanas de `Throttling:WindowSeconds` (60 s; 300 llamadas por IP y 60 por endpoint). Al superar
`RequestsPerWindow` o `RequestsPerEndpointPerWindow` la IP queda bloqueada `BanMinutes[n]` minutos según su
reincidencia reciente (5 min, 30 min, 1 día) y, pasado el último escalón, el doble cada vez hasta `MaxBanMinutes`;
tras `StrikeMemoryHours` sin incidencias vuelve al primer escalón. Mientras dura el bloqueo responde **429** con
`Retry-After` y ProblemDetails (`throttle.too_many_requests` / `throttle.banned`). Las rutas de `ExemptRoutes` no
cuentan para el límite por endpoint (sí para el de la IP): en la API, escudos, fotos, recortes del análisis y las
huellas y el avance que la web consulta cada pocos segundos (`/api/squads/{id}/stamp`, `…/callup/stamp`, `…/reschedule/stamp`, `…/video-analysis/stamp`,
`…/videos/progress`, `…/box-office/stamp`) y los toques de la taquilla en directo (`…/box-office/entries` y
`/api/box-office/{token}/entries`, también la huella del enlace de la puerta); en el servicio de vídeo, los trozos de una subida, la reproducción y la descarga. La IP es la que
deja `UseForwardedHeaders` con
`ReverseProxy:ForwardLimit` proxies de confianza delante (1 con Nginx solo, 2 con un túnel o un Caddy delante).
Es por proceso: con varias instancias haría falta compartir los contadores (Redis).

Aparte, los formularios públicos tienen su propio límite por IP (`Hosting/PublicRateLimits.cs`, el limitador de
ASP.NET Core con ventana fija; 429 con `Retry-After` y el código de cada uno): recuperar la contraseña, 5 enlaces cada
15 minutos (`auth.reset_too_many`) y 20 comprobaciones del enlace o intentos de ponerla; entrar con huella o cara, 60
pasos cada 15 minutos entre pedir el reto y entrar (`auth.passkey_too_many`; cada visita a «Entrar» pide un reto para el
autocompletado); pedir el piloto, 3 por hora.
