// Cada ApiHost pasa sus bases y carpetas a la API como variables de entorno del proceso (ver ApiHost): dos clases en
// paralelo se pisarían esas variables y acabarían en la misma base. Las clases de este proyecto van una tras otra.
[assembly: Xunit.CollectionBehavior(DisableTestParallelization = true)]
