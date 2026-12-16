using System.Diagnostics;
using Npgsql;

internal sealed record TableRef(string Schema, string Name)
{
    public string Qualified => $"{Quote(Schema)}.{Quote(Name)}";

    // pg_dump pattern syntax: double quotes keep case and make wildcard characters literal.
    public string DumpPattern => Qualified;

    public override string ToString() => Schema == "public" ? Name : $"{Schema}.{Name}";

    public static string Quote(string identifier) => "\"" + identifier.Replace("\"", "\"\"") + "\"";
}

internal sealed record FilteredTable(TableRef Table, IReadOnlyList<string> Columns, IReadOnlyList<string> SelectExpressions, string WhereClause);

/// <summary>A schema-only table whose rows for the selected runs are deleted in data-only mode.</summary>
internal sealed record ClearedTable(TableRef Table, string WhereClause);

/// <summary>
/// Describes which tables are cloned in full, which are cut down to the selected process runs, and which are
/// cloned as schema only (the licence list read model, regenerated locally afterwards, the image byte tables
/// and the write-only match table).
/// </summary>
internal sealed record SubsetPlan(
    IReadOnlyList<int> RunIds,
    // Ordered parents first, so copying in this order (and deleting in reverse) satisfies foreign keys.
    IReadOnlyList<FilteredTable> FilteredTables,
    IReadOnlyList<TableRef> SchemaOnlyTables,
    // Ordered children first.
    IReadOnlyList<ClearedTable> ClearedSchemaOnlyTables,
    IReadOnlyList<TableRef> FullTables,
    IReadOnlyList<TableRef> UnindexedRunTables)
{
    private const string RunIdColumn = "process_run_id";
    private const string ReadModelTable = "licence_list_item";
    private const int CopyBufferSize = 1 << 20;
    private static readonly TimeSpan ProgressInterval = TimeSpan.FromSeconds(10);

    // The verification source of truth: copied in full even though it has a process_run_id column.
    private static readonly TableRef[] AlwaysFullTables =
    [
        new("public", "licence_section_verification"),
        new("public", "licence_section_verification_backup"),
        new("public", "licence_section_verification_backup_version"),
    ];

    private static readonly TableRef[] SchemaOnlyNamedTables =
    [
        // Image bytes now live in S3 (the DB copy is only a fallback for rows never backfilled), so skip them.
        // Thumbnails are never read from the DB by the portal.
        new("public", "page_screenshot"),
        new("public", "page_screenshot_thumbnail"),
        // Write-only: rows are saved per label group but nothing reads them back (matches_result.data is what's read).
        // It has no index on matches_result_id, so cutting it down scans the whole table.
        new("public", "match"),
    ];

    // image_on_page rows are still needed (they list a page's images, with sizes), but not their bytes.
    // An empty bytea matches what new writes store now that the bytes go to S3.
    private static readonly Dictionary<(TableRef Table, string Column), string> ColumnOverrides = new()
    {
        [(new("public", "image_on_page"), "data")] = "''::bytea",
    };

    // Parent/child relationships that exist in practice but have no FK constraint.
    private static readonly (TableRef Child, string[] ChildColumns, TableRef Parent, string[] ParentColumns)[] ImplicitLinks =
    [
        (new("public", "match"), ["matches_result_id"], new("public", "matches_result"), ["matches_result_id"]),
        (new("public", "licence_set_type"), ["licence_set_id"], new("public", "licence_set"), ["licence_set_id"]),
    ];

    /// <summary>Tables whose data is not taken from the pg_dump archive.</summary>
    public IEnumerable<TableRef> TablesWithoutDumpedData => FilteredTables.Select(t => t.Table).Concat(SchemaOnlyTables);

    public static async Task<SubsetPlan> BuildAsync(NpgsqlConnection source, IReadOnlyList<int> runIds, IReadOnlyCollection<string> excludedSchemas)
    {
        var columns = await GetColumnsAsync(source, excludedSchemas);
        var links = await GetForeignKeysAsync(source, excludedSchemas);
        var runIndexedTables = await GetRunIndexedTablesAsync(source);

        foreach (var link in ImplicitLinks)
        {
            if (columns.ContainsKey(link.Child) && columns.ContainsKey(link.Parent))
            {
                links.Add(new Link(link.Child, link.ChildColumns, link.Parent, link.ParentColumns, IsConstraint: false));
            }
        }

        var alwaysFull = AlwaysFullTables.ToHashSet();
        var schemaOnly = columns.Keys.Where(t => IsReadModel(t) || SchemaOnlyNamedTables.Contains(t)).ToHashSet();

        // Work out which tables are filtered: those with a process_run_id column, plus anything that references a filtered table.
        var filtered = columns
            .Where(t => !alwaysFull.Contains(t.Key) && !schemaOnly.Contains(t.Key) && t.Value.Contains(RunIdColumn))
            .Select(t => t.Key)
            .ToHashSet();

        bool changed;
        do
        {
            changed = false;
            foreach (var link in links)
            {
                if (link.Child == link.Parent || !filtered.Contains(link.Parent)) continue;
                if (alwaysFull.Contains(link.Child) || schemaOnly.Contains(link.Child)) continue;
                changed |= filtered.Add(link.Child);
            }
        } while (changed);

        // Schema-only tables holding rows of the selected runs, directly or through a parent. Only data-only mode uses these.
        var cleared = schemaOnly.Where(t => columns[t].Contains(RunIdColumn)).ToHashSet();
        do
        {
            changed = false;
            foreach (var link in links)
            {
                if (link.Child == link.Parent || !schemaOnly.Contains(link.Child)) continue;
                if (!filtered.Contains(link.Parent) && !cleared.Contains(link.Parent)) continue;
                changed |= cleared.Add(link.Child);
            }
        } while (changed);

        // Any data referencing an empty table, or a full table referencing a cut-down one, would fail when the FKs are created.
        var broken = links
            .Where(l => l.IsConstraint && l.Child != l.Parent && !schemaOnly.Contains(l.Child)
                        && (schemaOnly.Contains(l.Parent) || (filtered.Contains(l.Parent) && !filtered.Contains(l.Child))))
            .Select(l => $"  {l.Child} -> {l.Parent}")
            .Distinct()
            .ToList();

        if (broken.Count > 0)
        {
            throw new InvalidOperationException(
                "These foreign keys would fail because the referenced table is cut down or left empty:" +
                Environment.NewLine + string.Join(Environment.NewLine, broken));
        }

        var runIdList = runIds.Count == 0 ? "NULL" : string.Join(", ", runIds);
        var whereClauses = new Dictionary<TableRef, string>();

        string WhereFor(TableRef table, HashSet<TableRef> visiting)
        {
            if (whereClauses.TryGetValue(table, out var existing)) return existing;
            if (!visiting.Add(table)) throw new InvalidOperationException($"Circular reference between filtered tables involving {table}");

            // Cut-down tables only follow cut-down parents; cleared tables may also follow cleared ones.
            bool IsScopedParent(TableRef parent) => filtered.Contains(parent) || (cleared.Contains(table) && cleared.Contains(parent));

            var conditions = new List<string>();
            if (columns[table].Contains(RunIdColumn))
            {
                conditions.Add($"{TableRef.Quote(RunIdColumn)} IN ({runIdList})");
            }

            foreach (var link in links.Where(l => l.Child == table && l.Parent != table && IsScopedParent(l.Parent)))
            {
                var childColumns = string.Join(", ", link.ChildColumns.Select(TableRef.Quote));
                var parentColumns = string.Join(", ", link.ParentColumns.Select(TableRef.Quote));
                conditions.Add($"({childColumns}) IN (SELECT {parentColumns} FROM {link.Parent.Qualified} WHERE {WhereFor(link.Parent, visiting)})");
            }

            visiting.Remove(table);
            var clause = string.Join(" AND ", conditions.Distinct());
            whereClauses[table] = clause;
            return clause;
        }

        var order = TopologicalOrder(filtered.Concat(cleared).ToHashSet(), links);

        var filteredTables = order
            .Where(filtered.Contains)
            .Select(t => new FilteredTable(
                t,
                columns[t],
                columns[t].Select(c => ColumnOverrides.GetValueOrDefault((t, c)) ?? TableRef.Quote(c)).ToList(),
                WhereFor(t, [])))
            .ToList();

        var clearedTables = order
            .Where(cleared.Contains)
            .Reverse()
            .Select(t => new ClearedTable(t, WhereFor(t, [])))
            .ToList();

        var fullTables = columns.Keys
            .Where(t => !filtered.Contains(t) && !schemaOnly.Contains(t))
            .OrderBy(t => t.Schema).ThenBy(t => t.Name)
            .ToList();

        var unindexed = filtered
            .Where(t => columns[t].Contains(RunIdColumn) && !runIndexedTables.Contains(t))
            .OrderBy(t => t.Schema).ThenBy(t => t.Name)
            .ToList();

        return new SubsetPlan(runIds, filteredTables, schemaOnly.OrderBy(t => t.Name).ToList(), clearedTables, fullTables, unindexed);
    }

    public void Print(bool dataOnly)
    {
        Console.WriteLine($"  Process runs: {string.Join(", ", RunIds)}");
        if (dataOnly)
        {
            Console.WriteLine($"  Rows for those runs replaced in target ({FilteredTables.Count}): {string.Join(", ", FilteredTables.Select(t => t.Table))}");
            Console.WriteLine($"  Rows for those runs deleted, not copied ({ClearedSchemaOnlyTables.Count}): {string.Join(", ", ClearedSchemaOnlyTables.Select(t => t.Table))}");
        }
        else
        {
            Console.WriteLine($"  Cut down to those runs ({FilteredTables.Count}): {string.Join(", ", FilteredTables.Select(t => t.Table))}");
            Console.WriteLine($"  Schema only, no data ({SchemaOnlyTables.Count}): {string.Join(", ", SchemaOnlyTables)}");
        }
        foreach (var ((table, column), expression) in ColumnOverrides)
        {
            if (FilteredTables.Any(t => t.Table == table)) Console.WriteLine($"  {table}.{column} copied as {expression}");
        }
        if (!dataOnly)
        {
            Console.WriteLine($"  Copied in full ({FullTables.Count}): {string.Join(", ", FullTables)}");
        }
        if (UnindexedRunTables.Count > 0)
        {
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine($"  No {RunIdColumn} index in source, so cutting these down scans the whole table: {string.Join(", ", UnindexedRunTables)}");
            Console.ResetColor();
        }
    }

    public async Task CopyFilteredTablesAsync(DbSettings source, DbSettings target, int parallelJobs)
    {
        using var throttle = new SemaphoreSlim(parallelJobs);

        await Task.WhenAll(FilteredTables.Select(async table =>
        {
            await throttle.WaitAsync();
            try
            {
                await using var sourceConnection = new NpgsqlConnection(source.ConnectionString(source.DbName, commandTimeout: 0));
                await using var targetConnection = new NpgsqlConnection(target.ConnectionString(target.DbName, commandTimeout: 0));
                await sourceConnection.OpenAsync();
                await targetConnection.OpenAsync();
                await CopyTableAsync(sourceConnection, targetConnection, table, countSelectedOnly: false);
            }
            finally
            {
                throttle.Release();
            }
        }));
    }

    /// <summary>
    /// Checks the target has every table this plan writes to or deletes from, with the source's columns,
    /// so data-only mode fails before anything changes.
    /// </summary>
    public async Task CheckTargetAsync(DbSettings target, IReadOnlyCollection<string> excludedSchemas)
    {
        await using var connection = new NpgsqlConnection(target.ConnectionString(target.DbName));
        await connection.OpenAsync();
        var targetColumns = await GetColumnsAsync(connection, excludedSchemas);

        var problems = new List<string>();
        foreach (var table in FilteredTables)
        {
            if (!targetColumns.TryGetValue(table.Table, out var existing))
            {
                problems.Add($"  {table.Table}: table missing");
                continue;
            }
            var missing = table.Columns.Except(existing).ToList();
            if (missing.Count > 0) problems.Add($"  {table.Table}: columns missing: {string.Join(", ", missing)}");
        }
        foreach (var table in ClearedSchemaOnlyTables)
        {
            if (!targetColumns.ContainsKey(table.Table)) problems.Add($"  {table.Table}: table missing");
        }

        if (problems.Count > 0)
        {
            throw new InvalidOperationException(
                "The target's schema doesn't match the source, so nothing was changed. Run the migrations on the target first:" +
                Environment.NewLine + string.Join(Environment.NewLine, problems));
        }
    }

    /// <summary>
    /// Data-only mode: in one target transaction, deletes the target's rows for the selected runs and copies the
    /// source's rows in their place. A run the target doesn't have yet is simply appended.
    /// </summary>
    public async Task ReplaceRunsAsync(DbSettings source, DbSettings target)
    {
        await using var sourceConnection = new NpgsqlConnection(source.ConnectionString(source.DbName, commandTimeout: 0));
        await using var targetConnection = new NpgsqlConnection(target.ConnectionString(target.DbName, commandTimeout: 0));
        await sourceConnection.OpenAsync();
        await targetConnection.OpenAsync();

        await using var transaction = await targetConnection.BeginTransactionAsync();

        try
        {
            Console.WriteLine("Deleting the target's rows for the selected runs...");
            var deletes = ClearedSchemaOnlyTables.Select(t => (t.Table, t.WhereClause))
                .Concat(FilteredTables.Reverse().Select(t => (t.Table, t.WhereClause)));
            foreach (var (table, whereClause) in deletes)
            {
                await using var delete = new NpgsqlCommand($"DELETE FROM {table.Qualified} WHERE {whereClause}", targetConnection, transaction);
                var deleted = await delete.ExecuteNonQueryAsync();
                if (deleted > 0) Console.WriteLine($"  {table}: {deleted:N0} rows deleted");
            }

            Console.WriteLine($"Copying {FilteredTables.Count} tables for the selected runs...");
            foreach (var table in FilteredTables)
            {
                await CopyTableAsync(sourceConnection, targetConnection, table, countSelectedOnly: true);
            }

            Console.WriteLine("Advancing id sequences...");
            await AdvanceSequencesAsync(targetConnection, transaction, FilteredTables.Select(t => t.Table));

            await transaction.CommitAsync();
        }
        catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.ForeignKeyViolation or PostgresErrorCodes.UniqueViolation)
        {
            throw new InvalidOperationException(
                $"{ex.MessageText}{(ex.Detail == null ? "" : $" ({ex.Detail})")}. Nothing was changed. " +
                "A foreign key error usually means a copied row refers to a table that data-only mode doesn't copy, and the target lacks that row. " +
                "A unique error usually means the target has locally created rows with the same ids. Use a full clone instead.",
                ex);
        }
    }

    private static async Task AdvanceSequencesAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, IEnumerable<TableRef> tables)
    {
        var sequences = new List<(string Sequence, string Table, string Column)>();
        await using (var list = new NpgsqlCommand(
                         """
                         SELECT s.oid::regclass::text, d.refobjid::regclass::text, quote_ident(a.attname)
                         FROM pg_depend d
                         JOIN pg_class s ON s.oid = d.objid AND s.relkind = 'S'
                         JOIN pg_attribute a ON a.attrelid = d.refobjid AND a.attnum = d.refobjsubid
                         WHERE d.classid = 'pg_class'::regclass
                           AND d.refclassid = 'pg_class'::regclass
                           AND d.deptype IN ('a', 'i')
                           AND d.refobjid = ANY(SELECT unnest(@tables)::regclass)
                         """, connection, transaction))
        {
            list.Parameters.AddWithValue("tables", tables.Select(t => t.Qualified).ToArray());
            await using var reader = await list.ExecuteReaderAsync();
            while (await reader.ReadAsync()) sequences.Add((reader.GetString(0), reader.GetString(1), reader.GetString(2)));
        }

        foreach (var (sequence, table, column) in sequences)
        {
            // Never move a sequence backwards: the target may hold rows with higher ids than the source.
            await using var setval = new NpgsqlCommand(
                $"SELECT setval('{sequence.Replace("'", "''")}'::regclass, GREATEST((SELECT COALESCE(MAX({column}), 0) FROM {table}), (SELECT last_value FROM {sequence})))",
                connection, transaction);
            await setval.ExecuteNonQueryAsync();
        }
    }

    private static async Task CopyTableAsync(NpgsqlConnection sourceConnection, NpgsqlConnection targetConnection, FilteredTable table, bool countSelectedOnly)
    {
        var stopwatch = Stopwatch.StartNew();
        var columnList = string.Join(", ", table.Columns.Select(TableRef.Quote));
        var selectList = string.Join(", ", table.SelectExpressions);
        var counter = new ByteCounter();

        Console.WriteLine($"  {table.Table}: started");
        using var stopProgress = new CancellationTokenSource();
        var progress = ReportProgressAsync(table.Table, stopwatch, counter, stopProgress.Token);

        try
        {
            await using var reader = await sourceConnection.BeginRawBinaryCopyAsync(
                $"COPY (SELECT {selectList} FROM {table.Table.Qualified} WHERE {table.WhereClause}) TO STDOUT (FORMAT BINARY)");
            await using var writer = await targetConnection.BeginRawBinaryCopyAsync(
                $"COPY {table.Table.Qualified} ({columnList}) FROM STDIN (FORMAT BINARY)");
            try
            {
                var buffer = new byte[CopyBufferSize];
                int read;
                while ((read = await reader.ReadAsync(buffer, CancellationToken.None)) > 0)
                {
                    await writer.WriteAsync(buffer.AsMemory(0, read), CancellationToken.None);
                    counter.Add(read);
                }
            }
            catch
            {
                await writer.CancelAsync();
                throw;
            }
        }
        finally
        {
            await stopProgress.CancelAsync();
            await progress;
        }

        // In data-only mode the target also holds other runs' rows, so count only the selected runs'. Otherwise count
        // the whole table: parents are still loading in parallel, so following their links would undercount.
        var countSql = countSelectedOnly
            ? $"SELECT count(*) FROM {table.Table.Qualified} WHERE {table.WhereClause}"
            : $"SELECT count(*) FROM {table.Table.Qualified}";
        await using var count = new NpgsqlCommand(countSql, targetConnection);
        var rows = (long)(await count.ExecuteScalarAsync())!;
        Console.WriteLine($"  {table.Table}: {rows:N0} rows, {FormatBytes(counter.Value)} in {stopwatch.Elapsed:hh\\:mm\\:ss}");
    }

    private static async Task ReportProgressAsync(TableRef table, Stopwatch stopwatch, ByteCounter counter, CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(ProgressInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                var bytes = counter.Value;
                Console.WriteLine(bytes == 0
                    ? $"  {table}: waiting for source query, {stopwatch.Elapsed:hh\\:mm\\:ss}"
                    : $"  {table}: {FormatBytes(bytes)}, {FormatBytes((long)(bytes / stopwatch.Elapsed.TotalSeconds))}/s, {stopwatch.Elapsed:hh\\:mm\\:ss}");
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static string FormatBytes(long bytes) => bytes switch
    {
        >= 1L << 30 => $"{bytes / (double)(1L << 30):0.00} GB",
        >= 1L << 20 => $"{bytes / (double)(1L << 20):0.0} MB",
        >= 1L << 10 => $"{bytes / (double)(1L << 10):0.0} KB",
        _ => $"{bytes} B",
    };

    /// <summary>Parents before children (FK and implicit links among the given tables; self-links ignored).</summary>
    private static List<TableRef> TopologicalOrder(HashSet<TableRef> tables, IEnumerable<Link> links)
    {
        var parents = tables.ToDictionary(t => t, _ => new HashSet<TableRef>());
        foreach (var link in links)
        {
            if (link.Child != link.Parent && tables.Contains(link.Child) && tables.Contains(link.Parent))
            {
                parents[link.Child].Add(link.Parent);
            }
        }

        var ordered = new List<TableRef>();
        var done = new HashSet<TableRef>();
        while (done.Count < tables.Count)
        {
            var ready = tables
                .Where(t => !done.Contains(t) && parents[t].All(done.Contains))
                .OrderBy(t => t.Schema).ThenBy(t => t.Name)
                .ToList();
            if (ready.Count == 0)
            {
                throw new InvalidOperationException(
                    $"Circular reference between tables: {string.Join(", ", tables.Where(t => !done.Contains(t)))}");
            }
            ordered.AddRange(ready);
            done.UnionWith(ready);
        }
        return ordered;
    }

    private static bool IsReadModel(TableRef table) =>
        table.Schema == "public" && (table.Name == ReadModelTable || table.Name.StartsWith(ReadModelTable + "_", StringComparison.Ordinal));

    /// <summary>Tables with an index whose first key column is process_run_id.</summary>
    private static async Task<HashSet<TableRef>> GetRunIndexedTablesAsync(NpgsqlConnection source)
    {
        await using var command = new NpgsqlCommand(
            """
            SELECT DISTINCT n.nspname::text, c.relname::text
            FROM pg_index i
            JOIN pg_class c ON c.oid = i.indrelid
            JOIN pg_namespace n ON n.oid = c.relnamespace
            JOIN pg_attribute a ON a.attrelid = i.indrelid AND a.attnum = i.indkey[0]
            WHERE a.attname = @column
            """, source);
        command.Parameters.AddWithValue("column", RunIdColumn);

        var tables = new HashSet<TableRef>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) tables.Add(new TableRef(reader.GetString(0), reader.GetString(1)));
        return tables;
    }

    private static async Task<Dictionary<TableRef, List<string>>> GetColumnsAsync(NpgsqlConnection source, IReadOnlyCollection<string> excludedSchemas)
    {
        await using var command = new NpgsqlCommand(
            """
            SELECT n.nspname::text, c.relname::text, a.attname::text
            FROM pg_class c
            JOIN pg_namespace n ON n.oid = c.relnamespace
            JOIN pg_attribute a ON a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped AND a.attgenerated = ''
            WHERE c.relkind IN ('r', 'p')
              AND NOT c.relispartition
              AND n.nspname NOT IN ('pg_catalog', 'information_schema')
              AND n.nspname NOT LIKE 'pg\_%'
              AND NOT (n.nspname = ANY(@excluded))
            ORDER BY n.nspname, c.relname, a.attnum
            """, source);
        command.Parameters.AddWithValue("excluded", excludedSchemas.ToArray());

        var columns = new Dictionary<TableRef, List<string>>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var table = new TableRef(reader.GetString(0), reader.GetString(1));
            if (!columns.TryGetValue(table, out var list)) columns[table] = list = [];
            list.Add(reader.GetString(2));
        }
        return columns;
    }

    private static async Task<List<Link>> GetForeignKeysAsync(NpgsqlConnection source, IReadOnlyCollection<string> excludedSchemas)
    {
        await using var command = new NpgsqlCommand(
            """
            SELECT cn.nspname::text, c.relname::text, pn.nspname::text, p.relname::text,
                   ARRAY(SELECT a.attname::text FROM unnest(con.conkey) WITH ORDINALITY k(attnum, ord)
                         JOIN pg_attribute a ON a.attrelid = con.conrelid AND a.attnum = k.attnum ORDER BY k.ord),
                   ARRAY(SELECT a.attname::text FROM unnest(con.confkey) WITH ORDINALITY k(attnum, ord)
                         JOIN pg_attribute a ON a.attrelid = con.confrelid AND a.attnum = k.attnum ORDER BY k.ord)
            FROM pg_constraint con
            JOIN pg_class c ON c.oid = con.conrelid
            JOIN pg_namespace cn ON cn.oid = c.relnamespace
            JOIN pg_class p ON p.oid = con.confrelid
            JOIN pg_namespace pn ON pn.oid = p.relnamespace
            WHERE con.contype = 'f'
              AND NOT (cn.nspname = ANY(@excluded))
              AND NOT (pn.nspname = ANY(@excluded))
            """, source);
        command.Parameters.AddWithValue("excluded", excludedSchemas.ToArray());

        var links = new List<Link>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            links.Add(new Link(
                new TableRef(reader.GetString(0), reader.GetString(1)),
                reader.GetFieldValue<string[]>(4),
                new TableRef(reader.GetString(2), reader.GetString(3)),
                reader.GetFieldValue<string[]>(5),
                IsConstraint: true));
        }
        return links;
    }

    private sealed record Link(TableRef Child, string[] ChildColumns, TableRef Parent, string[] ParentColumns, bool IsConstraint);

    private sealed class ByteCounter
    {
        private long _value;

        public long Value => Interlocked.Read(ref _value);

        public void Add(long bytes) => Interlocked.Add(ref _value, bytes);
    }
}
