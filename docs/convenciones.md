# Convenciones del backend

Lo que no se deduce del código y vale para cualquiera que lo toque (personas, Claude o Codex). La CI comprueba lo que
se puede comprobar: formato, estilo, nombres y avisos.

## Idioma

| Qué | Idioma | Ejemplo |
|---|---|---|
| Tipos, miembros, variables, parámetros, rutas de la API y códigos de error | Inglés | `BeginLicenseCheckoutCommand`, `/api/clubs/me/attendance`, `club.team_not_linked` |
| Nombres de los tests (frase en inglés con guiones bajos) | Inglés | `A_finished_run_is_deleted_but_one_still_running_is_kept` |
| Comentarios, documentación (README y `docs/`), mensajes de commit | Español | `// La primera factura ya está apuntada como el pago del alta.` |
| Todo texto que ve el usuario (mensajes de error, correos, avisos, `[Description]` de OpenAPI) | Español | `"Sesión de pago desconocida"` |

Restos que se quedan a propósito: el proyecto `Atilen.Analisis` (el Ojeador), el prefijo `TT_` de las variables de
entorno y `tt_analisis`, del nombre anterior de la app.

## Formato y estilo

- `.editorconfig` en la raíz manda: espacios (4 en C#, 2 en JSON, YAML y XML), UTF-8 sin BOM, salto de línea al final,
  namespaces de archivo, `using` fuera del namespace y ordenados (`System` primero), llaves en línea propia y guardas de
  una línea permitidas (`if (x is null) return;`).
- Nombres: interfaces con `I`, campos privados `_camelCase`, constantes y `static readonly` en PascalCase.
- La CI ejecuta `dotnet format Atilen.slnx --verify-no-changes`: si algo no cumple, falla. En local,
  `dotnet format Atilen.slnx` lo arregla (lo que no sabe arreglar solo, como un nombre, lo dice).
- `Directory.Build.props` trata los avisos como errores y `global.json` fija el SDK de .NET 10, así que las reglas son
  las mismas en local, en Docker y en la CI.
- El análisis de código va en modo `Recommended` (`AnalysisMode`). Las reglas que no aplican al proyecto están
  apagadas, cada una con su porqué, en `.editorconfig`; una excepción puntual se suprime en el miembro con
  `[SuppressMessage(..., Justification = "...")]`, con la justificación en español.
- Las migraciones de EF Core son código generado: ni se formatean ni se analizan.
- Sin comentarios XML (`///`). Un `//` breve solo cuando el porqué no se deduce del código.
- Documentación de la API con OpenAPI nativo y Scalar en `/docs`; los `[Description]` de los records la alimentan.
- Versiones de NuGet fijas en `Directory.Packages.props`, nunca con comodín.

## Capas y archivos

El flujo es `Endpoint → Repository → Application → Domain`, con `Infrastructure` implementando los contratos (ver
*Capas* en el README).

- **Un caso de uso por archivo**, dentro de la carpeta de su funcionalidad: el command o la query, su validador y su
  handler juntos (`Licensing/BeginLicenseCheckout.cs`). Los DTO que comparte la funcionalidad, en `<Funcionalidad>Dtos.cs`;
  los servicios internos que usan varios handlers, en su propio archivo.
- **Unas 300 líneas como guía**, no como regla: cuando un archivo pasa de ahí, se parte por lo que hace (un caso de uso,
  una regla, una pieza), no por contar líneas. Los catálogos (`ErrorCode`, `ErrorCatalog`) y el código generado
  quedan fuera.
- En el dominio, un agregado grande no se parte con `partial`: se le sacan objetos de valor o reglas a su propia clase.
- Los contratos de persistencia del dominio se llaman `I*Store`; las fachadas de la capa Repository, `I*Repository`.

## Tests

- Una clase por escenario, no un archivo con todo: los tests de una funcionalidad grande van en su carpeta
  (`Trainings/Alerts/...`), con el montaje común (*fixture*) en un archivo aparte.
- Lo que comparten varios tests (relojes falsos, cuentas de prueba, almacenes en memoria) va en `Support/`, una sola vez.
- Los tests que necesitan SQL Server local se omiten en la CI (`TT_RUN_LOCAL_SQL_TESTS=1` los activa).
- Sus bases, siempre con `TestDatabase` o `TestSql` (`tests/Atilen.Testing`): se borran solas, también las de una
  ejecución cortada (ver [*Migraciones y tests*](migraciones-y-tests.md)).
