# Cookies y analítica propia

- `CookieDefinitions`: lo que la web guarda en el navegador (necesarias y de preferencias, exentas; analítica, con
  consentimiento), editable desde `/jobs` → Cookies. `CookiePolicies`: versión vigente; publicar otra vuelve a preguntar.
- `CookieConsents`: cada elección (visitante anónimo, cuenta si la había, qué aceptó y con qué versión). Sin IP ni navegador.
  Cada una vale un año y se borra a los 2 (el trabajo `data-retention`), para poder demostrarla mientras tanto; al
  borrarse una cuenta, sus elecciones pierden el enlace a ella.
- `AnalyticsEvents`: páginas vistas, búsquedas y clics, solo de quien aceptó la analítica con la versión vigente (el
  servidor lo comprueba con el id de consentimiento; el de analítica, `tt.aid`, es otro y se borra al retirarlo). Guardan
  quién actúa (anónimo, jugador, técnico, club y su club) y de qué equipo, liga, partido o plantilla es la página. Se
  borran a los 13 meses. Informe en `/jobs` → Uso de la web (`GET /api/admin/analytics`), por club como actor o como página.
- En `CookieDefinitions` están también el service worker de la web (necesario) y la suscripción a las notificaciones
  push (de preferencias, solo si se activan), con los tipos de almacenamiento `ServiceWorker` y `PushSubscription`: ver
  [*Notificaciones push*](notificaciones-push.md). El acta interna en el móvil (`tt.sheet.*`: lo apuntado sin enviar y
  la copia para abrirla sin conexión) es necesaria: sin ella se perdería lo escrito sin cobertura. Las tarjetas plegadas
  del panel principal (`tt.panel.*`, en este navegador) son de preferencias: solo se guarda la que está plegada.
