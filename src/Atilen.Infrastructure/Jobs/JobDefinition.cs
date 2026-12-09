namespace Atilen.Infrastructure.Jobs;

// RealData: descarga de las webs a la base de datos reales; solo la ejecuta el entorno que tiene el bloqueo
// (RealDataLease) y su historial vive en esa base.
// External: lo ejecuta otro proceso (el servicio de vídeo) cuando le llega trabajo; aquí solo se enseña su historial.
// RunAtStartup: lo que calcula depende del código (no de lo que se ha descargado) y se rehace en cada arranque, sin esperar
// a que pase su intervalo: así lo guardado sigue la versión nueva de la fórmula.
internal sealed record JobDefinition(
    string Name, string Title, string Description, TimeSpan? Interval, TimeSpan FirstRunDelay, bool Enabled, WeeklySlot? Weekly = null,
    bool RealData = false, bool External = false, bool RunAtStartup = false);
