# Errores: códigos y mensajes en base de datos

Ningún mensaje de error va escrito en el código. Cada excepción lleva un **código** (`ErrorCode`, `Domain/Common/Errors`,
convención `área.motivo`) y sus argumentos; `DomainException`, `NotFoundException`, `ConflictException`,
`ForbiddenException`, `UnauthenticatedException` e `InvalidCredentialsException` derivan de `CodedException`. El
texto sale de la tabla **`ErrorMessages`** (código, idioma, plantilla con `{0}`, `{1}`...), cuya semilla es el
catálogo embebido `ErrorCatalog` (hoy solo español): la configuración de EF la vuelca con `HasData`, así que cada
migración que cambie el catálogo lleva las filas y al crear la base de datos desde cero quedan insertadas. Lo vigila
`ErrorMessagesSqlTests` (con SQL Server local): tras aplicar todas las migraciones a una base nueva, la tabla es
exactamente el catálogo. Una migración generada contra una instantánea que ya tenía el cambio sale vacía y el modelo
coincide igual (`EfModelTests` no lo ve); así faltaban en toda base nueva `callup.player_injured` y
`training.player_injured`, que `InternalSheetOpensAtKickoff` añade solo donde no están.

`GlobalExceptionHandler` resuelve el mensaje con `IErrorMessageResolver` (tabla cacheada 10 minutos) en el idioma de
`Accept-Language` (`es-ES,es;q=0.9` → `es`); si no hay traducción usa el español y, si el código no estuviera en la
tabla, la plantilla embebida. La respuesta ProblemDetails incluye el código en `code`:

```json
{ "status": 422, "title": "Regla de negocio incumplida", "detail": "CD Llanes no es un equipo del CD Lealtad: la licencia del club solo cubre su primer equipo y sus filiales.", "code": "club.team_not_filial" }
```

Lo que rechaza el propio framework antes de llegar al endpoint sale igual, con título, detalle y código del catálogo
(`Hosting/FrameworkProblems.cs`): un parámetro que falta o no se puede leer (`request.missing_parameter`, con su
nombre), un cuerpo que no es JSON válido (`request.invalid_body`), una ruta que no existe (`request.not_found`), un
token caducado o de antes de cambiar la contraseña (`auth.session_expired`) o una escritura del administrador
(`auth.admin_read_only`).

Las reglas de FluentValidation usan `WithCatalogMessage(ErrorCode.X, args)` (código + argumentos + texto por defecto)
y las de contraseña/email de Identity se mapean a `identity.*`; en los errores de validación cada campo lleva el
mensaje ya traducido. Para añadir un idioma: filas nuevas en `ErrorCatalog` (o directamente en la tabla) con el mismo
código y `Language` = "en", y la cultura en `UseRequestLocalization` (Program.cs). El test `ErrorCatalogTests`
comprueba que todo `ErrorCode` tiene mensaje.
