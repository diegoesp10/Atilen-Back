using System.Data;
using Atilen.Application.Jobs;
using Atilen.Infrastructure.Jobs;
using Atilen.Infrastructure.Teams;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Atilen.Infrastructure.RealData;

// Copia la base de datos reales a la base de este entorno, con los mismos Id, en una sola transacción y sobre una foto
// fija de la base real (aislamiento SNAPSHOT). Lo de cada entorno no se toca:
//   - el escudo que sube un club (Teams.CrestFromClub), las medidas del campo que apunta y las fichas que gestiona
//     (RosterEntries.ManagedByClub), con su foto y si están ocultas;
//   - lo que ya no está en la base real solo se borra si nada del entorno lo usa (un partido con acta interna, un árbitro
//     con notas…), y los ámbitos, las ligas, temporadas y equipos nunca.
// Solo copia y dice qué ha cambiado: los trabajos que dependen de ello los lanza quien la ejecuta (RealDataCopyWorker).
// SeedAsync hace lo contrario una sola vez: llena una base real vacía con los datos reales de la base de este entorno.
internal sealed class RealDataCopier(
    RealDataConnections connections,
    IServiceScopeFactory scopes,
    FileSystemCrestStorage crestFiles,
    ILogger<RealDataCopier> logger,
    TimeProvider? clock = null)
{
    // Aunque la base real parezca igual, se copia entera al menos cada tanto: hay cambios que la marca no ve (lo que la
    // administración de otro entorno toca en las tablas grandes, una corrección a mano).
    public static readonly TimeSpan ForceCopyAfter = TimeSpan.FromHours(1);

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly Lock _markLock = new();
    private (string Mark, DateTimeOffset At)? _lastCopy;

    private static readonly HashSet<string> NeverRemoved = ["SeasonYears", "Territories", "Competitions", "Seasons", "Teams"];

    private static readonly Dictionary<string, TableRule> Rules = new()
    {
        ["Teams"] = new(LocalColumns: ["CrestFromClub", "Profile_PitchLengthM", "Profile_PitchWidthM"],
            Expressions: new() { ["CrestKey"] = "CASE WHEN t.[CrestFromClub] = 1 THEN t.[CrestKey] ELSE s.[CrestKey] END" }),
        ["RosterEntries"] = new(LocalColumns: ["Hidden", "PhotoKey", "ManagedByClub"], LocalRows: "t.[ManagedByClub] = 1"),
    };

    private static readonly string[] IngestJobs =
        [JobNames.FootballData, JobNames.OfficialSheets, JobNames.WeeklySheets, JobNames.MatchOfficials, JobNames.LeagueZones, JobNames.Grounds, JobNames.CommitteeSanctions, JobNames.MatchReports];

    // La copia de cada pocos minutos: si la base real no ha cambiado desde la última copia (misma marca), no se copia.
    // force: se ha pedido (a mano, tras una descarga o un cambio de la administración en este proceso) y se copia siempre.
    public async Task<RealDataCopy> CopyIfChangedAsync(bool force, CancellationToken cancellationToken)
    {
        (string Mark, DateTimeOffset At)? last;
        lock (_markLock) last = _lastCopy;

        if (!force && last is { } previous && _clock.GetUtcNow() - previous.At < ForceCopyAfter)
        {
            await using var source = new SqlConnection(connections.RealData);
            await source.OpenAsync(cancellationToken);
            if (await ChangeMarkAsync(source, null, cancellationToken) == previous.Mark)
                return RealDataCopy.Unchanged(new JobOutcome("Sin cambios en la base de datos reales", [], Quiet: true));
        }

        return await CopyAsync(cancellationToken);
    }

    public async Task<RealDataCopy> CopyAsync(CancellationToken cancellationToken)
    {
        var tables = TableNames(RealDataModel.Copied);
        var startedAt = _clock.GetUtcNow();

        await using var source = new SqlConnection(connections.RealData);
        await source.OpenAsync(cancellationToken);
        await using var snapshot = (SqlTransaction)await source.BeginTransactionAsync(IsolationLevel.Snapshot, cancellationToken);
        // La marca de la misma foto fija que se copia: lo que se escriba después la cambia y se copiará la próxima vez.
        var mark = await ChangeMarkAsync(source, snapshot, cancellationToken);

        await using var target = new SqlConnection(connections.Environment);
        await target.OpenAsync(cancellationToken);
        await using var transaction = (SqlTransaction)await target.BeginTransactionAsync(cancellationToken);

        var plans = new List<TablePlan>();
        foreach (var table in tables)
        {
            var targetColumns = await RealDataSqlServer.ColumnsAsync(target, transaction, table, cancellationToken);
            var sourceColumns = (await RealDataSqlServer.ColumnsAsync(source, snapshot, table, cancellationToken)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var plan = new TablePlan(
                table,
                $"#rd_{table}",
                targetColumns.Where(sourceColumns.Contains).ToList(),
                await RealDataSqlServer.PrimaryKeyAsync(target, transaction, table, cancellationToken),
                await RealDataSqlServer.UniqueIndexesAsync(target, transaction, table, cancellationToken),
                await RealDataSqlServer.LocalReferencesAsync(target, transaction, table, tables, cancellationToken),
                Rules.GetValueOrDefault(table) ?? TableRule.None);
            plans.Add(plan);

            await RealDataSqlServer.ExecuteAsync(target, transaction, $"SELECT TOP 0 {RealDataCopySql.List(plan.Columns)} INTO {plan.Temp} FROM dbo.[{table}];", cancellationToken);
            await using var reader = await RealDataSqlServer.ReadAsync(source, snapshot, $"SELECT {RealDataCopySql.List(plan.Columns)} FROM dbo.[{table}];", cancellationToken);
            using var bulk = new SqlBulkCopy(target, SqlBulkCopyOptions.KeepNulls, transaction) { DestinationTableName = plan.Temp, BulkCopyTimeout = 300 };
            foreach (var column in plan.Columns) bulk.ColumnMappings.Add(column, column);
            await bulk.WriteToServerAsync(reader, cancellationToken);
        }

        // Primero se borra de hijas a madres (un acta sustituida deja libre su partido) y después se actualiza e inserta
        // de madres a hijas.
        var deleted = new Dictionary<string, int>();
        foreach (var plan in Enumerable.Reverse(plans))
            deleted[plan.Table] = NeverRemoved.Contains(plan.Table) ? 0 : await RealDataSqlServer.CountAsync(target, transaction, RealDataCopySql.DeleteSql(plan), cancellationToken);

        var changes = new List<RealDataTableChanges>();
        foreach (var plan in plans)
        {
            var updated = await RealDataSqlServer.CountAsync(target, transaction, RealDataCopySql.UpdateSql(plan), cancellationToken);
            var inserted = await RealDataSqlServer.CountAsync(target, transaction, RealDataCopySql.InsertSql(plan), cancellationToken);
            changes.Add(new RealDataTableChanges(plan.Table, inserted, updated, deleted[plan.Table]));
            await RealDataSqlServer.ExecuteAsync(target, transaction, $"DROP TABLE {plan.Temp};", cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        await snapshot.CommitAsync(cancellationToken);
        lock (_markLock) _lastCopy = mark is null ? null : (mark, startedAt);

        var crests = await CopyCrestFilesAsync(cancellationToken);
        var squads = await ReconcileSquadsAsync(cancellationToken);
        var changed = changes.Where(c => c.Total > 0).ToList();
        if (changed.Count == 0)
        {
            var extra = new List<string>();
            if (crests > 0) extra.Add($"{crests} escudos copiados");
            extra.AddRange(RealDataCopySummary.SquadLabels(squads));
            return RealDataCopy.Unchanged(new JobOutcome(extra.Count > 0 ? RealDataCopySummary.Join(extra) : "Sin cambios", [], Quiet: extra.Count == 0));
        }

        using (var scope = scopes.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<Atilen.Application.Search.SearchIndexHolder>().Invalidate();
            scope.ServiceProvider.GetRequiredService<Atilen.Application.Common.PublicDataCache>().Invalidate();
        }
        logger.LogInformation("Datos reales copiados: {Changes}", string.Join(", ", changed.Select(c => $"{c.Table} +{c.Inserted} ~{c.Updated} -{c.Deleted}")));

        var parts = changed.Select(c => $"{c.Total} {RealDataCopySummary.Labels.GetValueOrDefault(c.Table, c.Table)}").ToList();
        if (crests > 0) parts.Add($"{crests} escudos");
        parts.AddRange(RealDataCopySummary.SquadLabels(squads));
        return new RealDataCopy(new JobOutcome($"Nuevo o cambiado: {RealDataCopySummary.Join(parts)}", []), changed);
    }

    // Lo que la plantilla publicada dice ahora llega también a las plantillas de este entorno: las fichas repetidas de una
    // misma persona se juntan y quien no tenía posición toma la que publique la federación. Si falla, la copia ya está
    // hecha: se vuelve a intentar en la siguiente.
    private async Task<Atilen.Application.Squads.SquadReconciliationResult> ReconcileSquadsAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopes.CreateEnvironmentScope();
            return await scope.ServiceProvider.GetRequiredService<Atilen.Application.Squads.SquadRosterReconciliation>().ReconcileAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "No se pudieron conciliar las plantillas con la federación");
            return new(0, 0);
        }
    }

    // Una sola vez, al crear la base real: si está vacía, se llena con los datos reales de la base de este entorno (sin lo
    // de los clubes) y con el estado de sus descargas, para seguir donde iban (límites de peticiones, cola de actas…).
    public async Task<bool> SeedAsync(CancellationToken cancellationToken)
    {
        await using var target = new SqlConnection(connections.RealData);
        await target.OpenAsync(cancellationToken);
        if (await RealDataSqlServer.ScalarAsync<int>(target, null, "SELECT COUNT(*) FROM dbo.Competitions;", cancellationToken) > 0) return false;

        await using var source = new SqlConnection(connections.Environment);
        await source.OpenAsync(cancellationToken);
        if (await RealDataSqlServer.ScalarAsync<int>(source, null, "SELECT COUNT(*) FROM sys.tables WHERE name = 'Competitions';", cancellationToken) == 0) return false;

        var shared = TableNames(RealDataModel.SharedOnly.Where(t => t != typeof(TeamCrestImage) && t != typeof(RealDataIngester)));
        var jobRuns = TableNames([typeof(JobRun)]).Single();
        var tables = TableNames(RealDataModel.Copied).Concat(shared).Append(jobRuns).ToList();

        await using var transaction = (SqlTransaction)await target.BeginTransactionAsync(cancellationToken);
        // Las filas de partida de las migraciones (los ajustes de la pasada de las ligas) dejan paso a las del entorno.
        foreach (var table in Enumerable.Reverse(tables))
            await RealDataSqlServer.ExecuteAsync(target, transaction, $"DELETE FROM dbo.[{table}];", cancellationToken);

        foreach (var table in tables)
        {
            if (await RealDataSqlServer.ScalarAsync<int>(source, null, $"SELECT COUNT(*) FROM sys.tables WHERE name = '{table}';", cancellationToken) == 0) continue;

            var sourceColumns = (await RealDataSqlServer.ColumnsAsync(source, null, table, cancellationToken)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var columns = (await RealDataSqlServer.ColumnsAsync(target, transaction, table, cancellationToken)).Where(sourceColumns.Contains).ToList();
            var select = string.Join(", ", columns.Select(c => SeedExpression(table, c) is { } e ? $"{e} AS [{c}]" : $"[{c}]"));
            var where = table switch
            {
                "RosterEntries" => " WHERE [ExternalId] IS NOT NULL",
                _ when table == jobRuns => $" WHERE [Job] IN ({string.Join(", ", IngestJobs.Select(j => $"'{j}'"))})",
                _ => "",
            };

            var options = SqlBulkCopyOptions.KeepNulls | SqlBulkCopyOptions.CheckConstraints;
            if (await RealDataSqlServer.HasIdentityAsync(target, transaction, table, cancellationToken)) options |= SqlBulkCopyOptions.KeepIdentity;

            await using var reader = await RealDataSqlServer.ReadAsync(source, null, $"SELECT {select} FROM dbo.[{table}]{where};", cancellationToken);
            using var bulk = new SqlBulkCopy(target, options, transaction) { DestinationTableName = $"dbo.[{table}]", BulkCopyTimeout = 600 };
            foreach (var column in columns) bulk.ColumnMappings.Add(column, column);
            await bulk.WriteToServerAsync(reader, cancellationToken);
            logger.LogInformation("Base de datos reales: {Table} copiada desde este entorno", table);
        }

        var crests = 0;
        foreach (var (teamId, key) in await RealDataSqlServer.TeamCrestsAsync(target, transaction, cancellationToken))
        {
            if (await crestFiles.ReadAllBytesAsync(key, cancellationToken) is not { } file) continue;
            await using var insert = new SqlCommand(
                "INSERT INTO dbo.TeamCrestImages ([Key], TeamId, ContentType, Content, SavedAt) VALUES (@key, @team, @type, @content, SYSDATETIMEOFFSET());",
                target, transaction);
            insert.Parameters.AddWithValue("@key", key);
            insert.Parameters.AddWithValue("@team", teamId);
            insert.Parameters.AddWithValue("@type", file.ContentType);
            insert.Parameters.Add("@content", SqlDbType.VarBinary, -1).Value = file.Content;
            await insert.ExecuteNonQueryAsync(cancellationToken);
            crests++;
        }

        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation("Base de datos reales creada desde este entorno ({Crests} escudos)", crests);
        return true;
    }

    // Marca barata de «la base real ha cambiado»: lo escriben las descargas (su última ejecución terminada; mientras haya
    // una en marcha, null = cambia sin parar y se copia siempre), las actas que se piden al abrir un partido (su última
    // comprobación, que también trae el equipo arbitral) y lo que la administración cambia en las tablas pequeñas
    // (temporadas, ligas, equipos: suma de comprobación de sus filas).
    private static async Task<string?> ChangeMarkAsync(SqlConnection connection, SqlTransaction? transaction, CancellationToken cancellationToken)
    {
        var jobs = string.Join(", ", IngestJobs.Select(j => $"'{j}'"));
        var sql =
            $"SELECT (SELECT COUNT(*) FROM dbo.JobRuns WHERE Job IN ({jobs}) AND Status = @running AND StartedAt > DATEADD(hour, -6, SYSDATETIMEOFFSET())), " +
            $"(SELECT CONVERT(nvarchar(40), MAX(FinishedAt), 127) FROM dbo.JobRuns WHERE Job IN ({jobs})), " +
            "(SELECT CONCAT(COUNT_BIG(*), '/', CONVERT(nvarchar(40), MAX(CheckedAt), 127)) FROM dbo.OfficialSheets), " +
            "(SELECT CONCAT(COUNT_BIG(*), '/', CHECKSUM_AGG(BINARY_CHECKSUM(*))) FROM dbo.SeasonYears), " +
            "(SELECT CONCAT(COUNT_BIG(*), '/', CHECKSUM_AGG(BINARY_CHECKSUM(*))) FROM dbo.Territories), " +
            "(SELECT CONCAT(COUNT_BIG(*), '/', CHECKSUM_AGG(BINARY_CHECKSUM(*))) FROM dbo.Competitions), " +
            "(SELECT CONCAT(COUNT_BIG(*), '/', CHECKSUM_AGG(BINARY_CHECKSUM(*))) FROM dbo.Seasons), " +
            "(SELECT CONCAT(COUNT_BIG(*), '/', CHECKSUM_AGG(BINARY_CHECKSUM(*))) FROM dbo.Teams);";
        await using var command = new SqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue("@running", Atilen.Application.Jobs.JobRunStatus.Running);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken) || reader.GetInt32(0) > 0) return null;
        return string.Join('|', Enumerable.Range(1, reader.FieldCount - 1).Select(i => reader.IsDBNull(i) ? "" : reader.GetValue(i).ToString()));
    }

    private static string? SeedExpression(string table, string column) => (table, column) switch
    {
        ("RosterEntries", "Hidden" or "ManagedByClub") => "CAST(0 AS bit)",
        ("RosterEntries", "PhotoKey") => "CAST(NULL AS nvarchar(100))",
        ("Teams", "CrestKey") => "CASE WHEN [CrestFromClub] = 1 THEN NULL ELSE [CrestKey] END",
        ("Teams", "CrestFromClub") => "CAST(0 AS bit)",
        ("Teams", "Profile_PitchLengthM" or "Profile_PitchWidthM") => "CAST(NULL AS decimal(5,1))",
        _ => null,
    };

    // Los escudos que la base real tiene y el entorno aún no tiene en sus ficheros.
    private async Task<int> CopyCrestFilesAsync(CancellationToken cancellationToken)
    {
        await using var target = new SqlConnection(connections.Environment);
        await target.OpenAsync(cancellationToken);
        var missing = new List<string>();
        await using (var reader = await RealDataSqlServer.ReadAsync(target, null,
            "SELECT DISTINCT CrestKey FROM dbo.Teams WHERE CrestFromClub = 0 AND CrestKey IS NOT NULL;", cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                var key = reader.GetString(0);
                if (!crestFiles.Exists(key)) missing.Add(key);
            }
        }
        if (missing.Count == 0) return 0;

        await using var source = new SqlConnection(connections.RealData);
        await source.OpenAsync(cancellationToken);
        var copied = 0;
        foreach (var key in missing)
        {
            await using var command = new SqlCommand("SELECT Content FROM dbo.TeamCrestImages WHERE [Key] = @key;", source);
            command.Parameters.AddWithValue("@key", key);
            if (await command.ExecuteScalarAsync(cancellationToken) is not byte[] content) continue;
            await crestFiles.WriteAsync(key, content, cancellationToken);
            copied++;
        }
        return copied;
    }

    private List<string> TableNames(IEnumerable<Type> types)
    {
        using var scope = scopes.CreateScope();
        var model = scope.ServiceProvider.GetRequiredService<RealDataDbContext>().Model;
        return types.Select(t => model.FindEntityType(t)?.GetTableName()
            ?? throw new InvalidOperationException($"{t.Name} no está en el modelo de la base de datos reales.")).ToList();
    }
}
